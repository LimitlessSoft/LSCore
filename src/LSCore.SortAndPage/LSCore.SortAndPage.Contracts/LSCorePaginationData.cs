namespace LSCore.SortAndPage.Contracts;

public record LSCorePaginationData(int Page, int PageSize, int TotalCount)
{
	/// <summary>
	/// Number of pages the result set spans. Returns <c>0</c> for a non-positive
	/// <see cref="PageSize"/> or <see cref="TotalCount"/> rather than throwing or reporting a
	/// negative page count, since this record can be constructed directly with any values.
	/// </summary>
	public int TotalPages =>
		PageSize <= 0 || TotalCount <= 0
			? 0
			: TotalCount / PageSize + (TotalCount % PageSize == 0 ? 0 : 1);
}
