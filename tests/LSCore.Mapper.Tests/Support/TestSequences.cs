namespace LSCore.Mapper.Tests.Support;

/// <summary>
/// A sequence that counts how many times it is enumerated, so a test can prove
/// <c>ToMappedList</c> walks its source exactly once.
/// </summary>
internal sealed class CountingEnumerable<T>(IEnumerable<T> items) : IEnumerable<T>
{
	public int EnumerationCount { get; private set; }

	public int ItemsYielded { get; private set; }

	public IEnumerator<T> GetEnumerator()
	{
		EnumerationCount++;
		return Enumerate().GetEnumerator();
	}

	private IEnumerable<T> Enumerate()
	{
		foreach (var item in items)
		{
			ItemsYielded++;
			yield return item;
		}
	}

	System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() =>
		GetEnumerator();
}
