using LSCore.Exceptions;
using LSCore.SortAndPage.Contracts;

namespace LSCore.SortAndPage.Domain;

public static class Extensions
{
	/// <exception cref="LSCoreBadRequestException">
	/// Thrown if the request carries a page size or current page that cannot be paged with; see
	/// <see cref="LSCoreSortableAndPageableRequest{TSortColumn}.Validate"/>.
	/// </exception>
	public static LSCoreSortedAndPagedResponse<T> ToSortedAndPagedResponse<T, TSortColumn>(
		this IQueryable<T> source,
		LSCoreSortableAndPageableRequest<TSortColumn> request,
		Dictionary<TSortColumn, LSCoreSortRule<T>> sortRules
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
			Payload = source.SortAndPageQuery(request, sortRules).ToList(),
		};
	}

	/// <exception cref="LSCoreBadRequestException">
	/// Thrown if the request carries a page size or current page that cannot be paged with; see
	/// <see cref="LSCoreSortableAndPageableRequest{TSortColumn}.Validate"/>.
	/// </exception>
	public static LSCoreSortedAndPagedResponse<TPayload> ToSortedAndPagedResponse<
		T,
		TSortColumn,
		TPayload
	>(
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
				.AsEnumerable()
				.Select(mapFunc)
				.ToList(),
		};
	}
}
