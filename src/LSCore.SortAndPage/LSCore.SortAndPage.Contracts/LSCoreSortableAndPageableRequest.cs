using LSCore.Exceptions;

namespace LSCore.SortAndPage.Contracts;

public class LSCoreSortableAndPageableRequest<TSortColumn> : LSCoreSortableRequest<TSortColumn>
	where TSortColumn : struct
{
	/// <summary>
	/// Largest <see cref="PageSize"/> allowed unless <see cref="MaxPageSize"/> is overridden.
	/// </summary>
	public const int DefaultMaxPageSize = 1000;

	public int PageSize { get; set; } = 10;
	public int CurrentPage { get; set; } = 1;

	/// <summary>
	/// Upper bound enforced on <see cref="PageSize"/>. Override it on a request that legitimately
	/// serves larger pages; <see cref="int.MaxValue"/> disables the bound entirely.
	/// </summary>
	public virtual int MaxPageSize => DefaultMaxPageSize;

	/// <summary>
	/// Rejects the values paging cannot be performed with. These properties are bound straight
	/// from the query string, so without this a <c>?pageSize=0</c> reaches
	/// <see cref="LSCorePaginationData.TotalPages"/> as a division by zero and a
	/// <c>?currentPage=0</c> reaches the query as a negative <c>Skip</c>.
	/// </summary>
	/// <exception cref="LSCoreBadRequestException">
	/// Thrown if the page size is outside <c>1..</c><see cref="MaxPageSize"/>, or the current page
	/// is below <c>1</c>. The exceptions middleware turns it into a 400.
	/// </exception>
	public void Validate()
	{
		if (PageSize < 1)
			throw new LSCoreBadRequestException(
				$"{nameof(PageSize)} must be at least 1, but was {PageSize}."
			);

		if (PageSize > MaxPageSize)
			throw new LSCoreBadRequestException(
				$"{nameof(PageSize)} must be at most {MaxPageSize}, but was {PageSize}."
			);

		if (CurrentPage < 1)
			throw new LSCoreBadRequestException(
				$"{nameof(CurrentPage)} must be at least 1, but was {CurrentPage}."
			);
	}
}
