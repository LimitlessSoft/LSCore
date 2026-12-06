# SortAndPage Internals

This document covers the internal design and implementation details of the `LSCore.SortAndPage` module for contributors.

---

## Project Structure

```
src/LSCore.SortAndPage/
  LSCore.SortAndPage.Contracts/          # Models, sort rules, IQueryable extensions
    LSCoreSortRule.cs
    LSCoreSortableRequest.cs
    LSCoreSortableAndPageableRequest.cs
    LSCoreSortedAndPagedResponse.cs
    LSCorePaginationData.cs
    QueryableExtensions.cs
  LSCore.SortAndPage.Domain/             # Query-execution extensions
    Extensions.cs
```

Tests live in `tests/LSCore.SortAndPage.Tests` and run most cases twice, against LINQ-to-Objects and against SQLite, because translation is where sorting and paging differ (`GeneratedSqlTests` asserts on the emitted SQL). The sample app is `src/SampleApps/SortAndPage/Sample.SortAndPage.Api`.

The module is split into two assemblies:

- **Contracts** -- Depends only on `LSCore.Exceptions` (for the `LSCoreBadRequestException` thrown by request validation). Contains everything needed to define requests, responses, and build (but not execute) sorted/paged queries. This package can be referenced by API contract libraries, shared DTOs, or anywhere that should not take a dependency on EF Core or other data-access concerns.
- **Domain** -- Depends on Contracts and `LSCore.Exceptions`. Contains `ToSortedAndPagedResponse`, which actually executes the query (calls `.Count()`, `.ToList()`) and returns a populated response object.

Both target `net10.0` with nullable reference types and implicit usings enabled.

---

## How Sorting Is Applied Dynamically

Sorting is driven by two pieces of configuration the consumer provides:

1. A **sort column enum** (`TSortColumn : struct`) that enumerates the allowed sort fields.
2. A **sort rules dictionary** (`Dictionary<TSortColumn, LSCoreSortRule<T>>`) that maps each enum value to a LINQ `Expression<Func<T, object>>`.

The actual sorting logic lives in `QueryableExtensions.SortQuery`:

```csharp
public static IQueryable<T> SortQuery<T, TSortColumn>(
    this IQueryable<T> source,
    LSCoreSortableRequest<TSortColumn> request,
    Dictionary<TSortColumn, LSCoreSortRule<T>> sortRules
)
    where TSortColumn : struct
    where T : class
{
    if (!request.SortColumn.HasValue)
        return source;

    source =
        request.SortDirection == ListSortDirection.Descending
            ? source.OrderByDescending(sortRules[request.SortColumn.Value].SortExpression)
            : source.OrderBy(sortRules[request.SortColumn.Value].SortExpression);

    return source;
}
```

Key behaviors:

- **No sort column = no-op.** When `SortColumn` is `null`, the source query is returned unchanged and no `ORDER BY` is emitted. The engine decides the row order, and when this is combined with paging (`LIMIT`/`OFFSET` with no `ORDER BY`), consecutive pages can repeat or skip rows. Paged endpoints should always sort, or the caller should order the source before passing it in.
- **Replaces, does not extend.** `SortQuery` calls `OrderBy`/`OrderByDescending`, not `ThenBy`, so a sort column overrides any ordering already on the source. There is only ever one sort key, so ties are ordered however the provider likes.
- **Dictionary lookup.** The sort column enum value is used as a dictionary key via the indexer, unguarded. A column with no rule throws `KeyNotFoundException`. `SortColumn` is client-supplied (and model binding also accepts numeric values that are not declared on the enum), so an unmapped value in the query string becomes a 500, not a 400. Cover every enum value with a rule.
- **Expression-based.** Because `LSCoreSortRule<T>` stores an `Expression<Func<T, object>>`, the sort expression is translatable by LINQ providers such as Entity Framework Core. The expression tree is handed directly to `OrderBy` / `OrderByDescending`, so the sort is performed at the database level. String ordering follows the database collation, so it can differ from an in-memory (culture-sensitive) sort.
- **Sort direction.** Uses `System.ComponentModel.ListSortDirection`, which has two values: `Ascending` (0) and `Descending` (1). The default on `LSCoreSortableRequest` is `Ascending`. Only `Descending` is tested for, so any other value -- including an undeclared numeric one -- sorts ascending.

---

## How Pagination Is Calculated

Pagination is a two-step process:

### Step 1: Build the paged query

`QueryableExtensions.SortAndPageQuery` validates the request, then chains sorting with `Skip`/`Take`:

```csharp
public static IQueryable<T> SortAndPageQuery<T, TSortColumn>(
    this IQueryable<T> source,
    LSCoreSortableAndPageableRequest<TSortColumn> request,
    Dictionary<TSortColumn, LSCoreSortRule<T>> sortRules
)
    where TSortColumn : struct
    where T : class
{
    request.Validate();

    return source
        .SortQuery(request, sortRules)
        .Skip((request.CurrentPage - 1) * request.PageSize)
        .Take(request.PageSize);
}
```

`CurrentPage` is 1-based, so page 1 skips 0 items, page 2 skips `PageSize` items, and so on. Defaults are `PageSize = 10` and `CurrentPage = 1`.

The `Skip` argument is computed in unchecked `int` arithmetic. `Validate()` only puts a lower bound on `CurrentPage`, so a huge page number (for example `300_000_000` with `PageSize = 10`) overflows to a negative skip, which LINQ-to-Objects and SQLite clamp to zero: the client silently gets page one's rows. Pinned by `SortAndPageQuery_silently_serves_page_one_when_the_skip_overflows`.

### Request validation

`LSCoreSortableAndPageableRequest<TSortColumn>.Validate()` rejects values paging cannot be performed with. These properties are bound straight from the query string, so without it `?currentPage=0` would become a negative `Skip` and `?pageSize=0` an always-empty page (`TotalPages` itself already guards against a non-positive page size and returns `0`). It throws `LSCoreBadRequestException` (a 400 through the exceptions middleware) when:

- `PageSize < 1`,
- `PageSize > MaxPageSize`, or
- `CurrentPage < 1`.

`MaxPageSize` is a `virtual` get-only property returning the public constant `DefaultMaxPageSize` (`1000`). A request type that legitimately serves larger pages overrides it; returning `int.MaxValue` disables the bound:

```csharp
public class ExportRequest : LSCoreSortableAndPageableRequest<ProductSortColumn>
{
    public override int MaxPageSize => 10_000;
}
```

Checks run in that order and the first failure wins; the message names the property and the offending value (for example `PageSize must be at most 1000, but was 5000.`).

`Validate()` is called by `SortAndPageQuery` and by both `ToSortedAndPagedResponse` overloads, so callers do not need to invoke it themselves. Because it runs first, a bad page size is reported as a 400 even when the sort column is also unmapped. `SortQuery` does not validate (it takes the sort-only `LSCoreSortableRequest<TSortColumn>`).

### Step 2: Execute and build the response

`Extensions.ToSortedAndPagedResponse` in the Domain package issues two queries against the source:

```csharp
public static LSCoreSortedAndPagedResponse<T> ToSortedAndPagedResponse<T, TSortColumn>(
    this IQueryable<T> source,
    LSCoreSortableAndPageableRequest<TSortColumn> request,
    Dictionary<TSortColumn, LSCoreSortRule<T>> sortRules
)
    where TSortColumn : struct
    where T : class
{
    request.Validate();         // <-- before any query runs

    return new()
    {
        Pagination = new LSCorePaginationData(
            request.CurrentPage,
            request.PageSize,
            source.Count()          // <-- Query 1: COUNT
        ),
        Payload = source
            .SortAndPageQuery(request, sortRules)
            .ToList(),              // <-- Query 2: SELECT with ORDER BY, OFFSET, FETCH
    };
}
```

Validating up front means an invalid request is rejected before the `COUNT` query is issued.

1. `source.Count()` -- translated to `SELECT COUNT(*) ...` by EF Core. This hits the **unsorted, unpaged source** to get the total item count.
2. `source.SortAndPageQuery(...).ToList()` -- translated to a `SELECT ... ORDER BY ...` with the provider's paging clause (`LIMIT`/`OFFSET` on SQLite and PostgreSQL, `OFFSET ... FETCH NEXT` on SQL Server) that retrieves only the current page.

Both queries run against the original `source` IQueryable, so any `Where` clauses the caller has already appended are included in both the count and the data retrieval. Nothing ties the two executions together (no transaction, no snapshot), so a row inserted or deleted between them makes `TotalCount` disagree with `Payload` (pinned by `Response_total_can_disagree_with_the_payload_it_returns`).

`Payload` and `Pagination` are declared nullable on `LSCoreSortedAndPagedResponse<TPayload>`, but these extensions always assign both. `Pagination.Page` echoes `CurrentPage` even when it is past the last page (the payload is then empty).

### Total pages calculation

`LSCorePaginationData.TotalPages` is a computed property:

```csharp
public int TotalPages =>
    PageSize <= 0 || TotalCount <= 0
        ? 0
        : TotalCount / PageSize + (TotalCount % PageSize == 0 ? 0 : 1);
```

This is integer-division ceiling: if there is any remainder, an extra page is added. For example, 55 items with a page size of 10 gives `55 / 10 + 1 = 6` total pages. If the count divides evenly (e.g., 50 items), no extra page is added: `50 / 10 + 0 = 5`. Because `LSCorePaginationData` is a public record that can be constructed with any values, a non-positive `PageSize` or `TotalCount` yields `0` rather than throwing or going negative.

---

## The Mapping Overload

The second `ToSortedAndPagedResponse` overload accepts a `Func<T, TPayload>` to project entities into a different type:

```csharp
public static LSCoreSortedAndPagedResponse<TPayload> ToSortedAndPagedResponse<T, TSortColumn, TPayload>(
    this IQueryable<T> source,
    LSCoreSortableAndPageableRequest<TSortColumn> request,
    Dictionary<TSortColumn, LSCoreSortRule<T>> sortRules,
    Func<T, TPayload> mapFunc
)
    where TSortColumn : struct
    where T : class
{
    request.Validate();

    return new()
    {
        Pagination = new LSCorePaginationData(
            request.CurrentPage,
            request.PageSize,
            source.Count()
        ),
        Payload = source
            .SortAndPageQuery(request, sortRules)
            .AsEnumerable()         // <-- Switches to client-side evaluation
            .Select(mapFunc)
            .ToList(),
    };
}
```

The key difference is the `.AsEnumerable()` call before `.Select(mapFunc)`. This is necessary because `mapFunc` is a `Func<T, TPayload>` (a delegate), not an `Expression<Func<T, TPayload>>` (an expression tree). LINQ-to-Entities providers like EF Core cannot translate arbitrary delegates into SQL. By calling `.AsEnumerable()` first, the sorted-and-paged rows are materialized into memory, and the mapping runs in-process.

This means the database query still only retrieves `PageSize` rows (the `Skip`/`Take` runs server-side), but the projection from `T` to `TPayload` happens client-side.

---

## Design Decisions

### Why two packages?

The Contracts package is intentionally kept free of data-access dependencies (its only reference is `LSCore.Exceptions`) so it can be shared across project boundaries. An API client library, for instance, can reference Contracts to get the request/response types without pulling in any data-access logic. The Domain package carries the query-execution code and depends on Contracts.

### Why `Expression<Func<T, object>>` instead of a strongly typed expression?

Using `object` as the return type of the sort expression allows a single `Dictionary<TSortColumn, LSCoreSortRule<T>>` to hold expressions that sort by properties of different types (e.g., `string`, `int`, `DateTime`). EF Core handles the boxing/unboxing at the expression-tree level and still generates correct SQL. A generic return type would require the dictionary values to all share the same sort-property type, which would be impractical.

### Why `ListSortDirection` from `System.ComponentModel`?

`ListSortDirection` is a well-known BCL enum with two values (`Ascending`, `Descending`). It avoids introducing a custom enum for the same concept, and ASP.NET model binding accepts it from the query string either by name (`Ascending` / `Descending`) or by numeric value -- including numbers the enum does not declare, which `SortQuery` treats as ascending.

### Why is `SortColumn` nullable?

Making `SortColumn` nullable (`TSortColumn?`) allows clients to omit the sort parameter entirely. When omitted, `SortQuery` returns the source unchanged, preserving whatever default ordering the underlying query has. This is a common pattern for list endpoints where sorting is optional.

### Why 1-based page numbers?

`CurrentPage` defaults to `1` and the `Skip` calculation is `(CurrentPage - 1) * PageSize`. One-based indexing is the natural mental model for end-users and API consumers ("give me page 1"), as opposed to zero-based offsets which are an implementation detail.

### Count before or after sorting?

`source.Count()` is called on the original source before any sort/page operations. This is correct because sorting does not change the total count, and the count needs to reflect all items matching the base query's filters, not just the current page. Running count on the unsorted source also avoids any potential overhead from the `ORDER BY` in the count query.

---

## Potential Considerations for Contributors

- **Missing sort rules.** If a `TSortColumn` value is sent by a client but not present in the sort rules dictionary, a `KeyNotFoundException` will be thrown (a 500, since it is not an LSCore exception). Callers must ensure all enum values are covered.
- **No default sort.** Paging without a `SortColumn` emits no `ORDER BY`, so page contents are not deterministic.
- **Skip overflow.** A very large `CurrentPage` overflows the `Skip` computation and serves page one (see above). `Validate()` has no upper bound on `CurrentPage`.
- **Page size bound.** `PageSize` above `MaxPageSize` (default `1000`) is rejected with a 400. Endpoints that need bigger pages must use a request type that overrides `MaxPageSize`.
- **Two database round-trips.** `ToSortedAndPagedResponse` issues a `COUNT` query and a `SELECT` query separately. This is standard for offset-based pagination but is worth keeping in mind for performance-sensitive scenarios.
- **Client-side mapping.** The mapping overload uses `.AsEnumerable()` before `.Select(mapFunc)`, which means the full entity is loaded from the database before projection. If entities are large and only a few fields are needed, consumers may want to apply a server-side `Select` projection before calling `ToSortedAndPagedResponse`, or use the non-mapping overload with a pre-projected queryable.
