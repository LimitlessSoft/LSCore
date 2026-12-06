# Sort and page

How `LSCore.SortAndPage` turns a client request into an `ORDER BY` plus `Skip`/`Take`, validates
paging parameters, and executes the count and page queries.

**Packages:** `LSCore.SortAndPage.Contracts` (request/response models, `LSCoreSortRule<T>`, and
the `QueryableExtensions` that *build* queries) and `LSCore.SortAndPage.Domain`
(`ToSortedAndPagedResponse`, which *executes* them); see
[Architecture overview](../architecture/overview.md). Contracts is kept free of data-access
dependencies so API contract libraries and clients can share the request/response types.

Tests in `tests/LSCore.SortAndPage.Tests` run most cases twice, against LINQ-to-Objects and
against SQLite, because translation is where the two differ; `GeneratedSqlTests` asserts on the
emitted SQL. Sample app: `src/SampleApps/SortAndPage/Sample.SortAndPage.Api`.

## Sorting

The consumer supplies an enum of sortable columns (`TSortColumn : struct`) and a
`Dictionary<TSortColumn, LSCoreSortRule<T>>`, each rule wrapping an
`Expression<Func<T, object>> SortExpression`. `QueryableExtensions.SortQuery`:

```csharp
if (!request.SortColumn.HasValue)
    return source;

return request.SortDirection == ListSortDirection.Descending
    ? source.OrderByDescending(sortRules[request.SortColumn.Value].SortExpression)
    : source.OrderBy(sortRules[request.SortColumn.Value].SortExpression);
```

- **No sort column, no `ORDER BY`.** The source is returned unchanged. `SortColumn` is nullable so
  clients can omit it.
- **Replaces, does not extend.** `OrderBy`, not `ThenBy`: any ordering already on the source is
  overridden, and with a single sort key ties come back in whatever order the provider likes.
- **Unguarded dictionary indexer.** A column with no rule throws `KeyNotFoundException`.
- **Translated, not in-memory.** The expression tree goes straight into `OrderBy`, so EF Core sorts
  in the database; string order follows the database collation. The `object` return type lets one
  dictionary hold keys of different property types (`string`, `int`, `DateTime`); EF Core handles
  the boxing at expression-tree level.
- **Direction.** `System.ComponentModel.ListSortDirection` (a BCL enum, bound from the query
  string by name or number), default `Ascending`. Only `Descending` is tested for, so anything
  else, including an undeclared numeric value, sorts ascending.

## Paging

`QueryableExtensions.SortAndPageQuery` calls `request.Validate()`, then
`SortQuery(...).Skip((CurrentPage - 1) * PageSize).Take(PageSize)`. `CurrentPage` is 1-based
(the natural model for API callers); defaults are `CurrentPage = 1`, `PageSize = 10`.

### Request validation

`LSCoreSortableAndPageableRequest<TSortColumn>.Validate()` throws `LSCoreBadRequestException` for,
in this order (first failure wins):

1. `PageSize < 1`
2. `PageSize > MaxPageSize`
3. `CurrentPage < 1`

The message names the property and value, e.g. `PageSize must be at most 1000, but was 5000.`
`MaxPageSize` is a `virtual` get-only property returning the constant `DefaultMaxPageSize`
(`1000`); a request type can override it (`int.MaxValue` disables the bound). Without validation,
`?currentPage=0` would become a negative `Skip` and `?pageSize=0` an always-empty page.

`Validate()` runs inside `SortAndPageQuery` and at the start of both `ToSortedAndPagedResponse`
overloads, so callers never call it themselves, an invalid request is rejected before the `COUNT`
query, and a bad page size is reported as a 400 even when the sort column is also unmapped.
`SortQuery` does not validate (it takes the sort-only `LSCoreSortableRequest<TSortColumn>`).

### Executing: ToSortedAndPagedResponse

Both overloads in `LSCore.SortAndPage.Domain.Extensions` issue two queries against the
caller's `source` (so the caller's `Where` clauses apply to both):

1. `source.Count()` on the **unsorted, unpaged** source → `LSCorePaginationData(CurrentPage, PageSize, count)`.
   Sorting cannot change the count, and leaving it off avoids an `ORDER BY` in the count query.
2. `source.SortAndPageQuery(...).ToList()` → `Payload`, with the provider's paging clause
   (`LIMIT`/`OFFSET` on SQLite and PostgreSQL, `OFFSET … FETCH NEXT` on SQL Server).

The mapping overload (`Func<T, TPayload> mapFunc`) inserts `.AsEnumerable()` before
`.Select(mapFunc)`: a delegate cannot be translated to SQL, so the page is still limited
server-side but full entities are materialized and projected in memory. To fetch fewer columns,
project with a server-side `Select` before calling the non-mapping overload.

`Payload` and `Pagination` are nullable on `LSCoreSortedAndPagedResponse<TPayload>`, but both
overloads always assign them. `Pagination.Page` echoes `CurrentPage` even past the last page (the
payload is then empty).

`LSCorePaginationData.TotalPages` is a ceiling division, `TotalCount / PageSize` plus one if there
is a remainder (55 items / 10 → 6; 50 / 10 → 5), and `0` when `PageSize` or `TotalCount` is
non-positive, since the public record can be constructed with any values.

## Known warts

- **Unmapped sort column is a 500.** `SortColumn` is client-supplied, and model binding also
  accepts numeric values not declared on the enum, so a value with no rule becomes an unhandled
  `KeyNotFoundException` instead of a 400. Every enum value needs a rule.
- **Paging without sorting is non-deterministic.** No `SortColumn` means `LIMIT`/`OFFSET` with no
  `ORDER BY`, so consecutive pages can repeat or skip rows. Paged endpoints should always sort, or
  order the source first.
- **`Skip` overflow serves page one.** The skip is unchecked `int` arithmetic and `Validate()` has
  no upper bound on `CurrentPage`; e.g. `300_000_000` with `PageSize = 10` overflows to a negative
  skip, which LINQ-to-Objects and SQLite clamp to zero. Pinned by
  `SortAndPageQuery_silently_serves_page_one_when_the_skip_overflows`.
- **Count and page can disagree.** The two queries share no transaction or snapshot, so a row
  inserted or deleted between them makes `TotalCount` disagree with `Payload`. Pinned by
  `Response_total_can_disagree_with_the_payload_it_returns`.
- **Collation-dependent string order** can differ from an in-memory, culture-sensitive sort.
