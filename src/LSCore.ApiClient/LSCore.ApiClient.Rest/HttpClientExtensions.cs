using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Web;

namespace LSCore.ApiClient.Rest;

public static class HttpClientExtensions
{
	private static string ConvertToQueryParameters(object obj, bool prependWithQuestionMark = true)
	{
		var parameters = obj.GetType()
			.GetProperties()
			.SelectMany(p => FormatProperty(p, p.GetValue(obj)));

		var query = string.Join("&", parameters);

		if (query.Length == 0)
			return string.Empty;

		return (prependWithQuestionMark ? "?" : "") + query;
	}

	private static IEnumerable<string> FormatProperty(PropertyInfo property, object? value)
	{
		if (value is null)
			yield break;

		var name = HttpUtility.UrlEncode(property.Name);

		if (value is IEnumerable enumerable and not string)
		{
			foreach (var item in enumerable)
			{
				if (item is null)
					continue;

				yield return $"{name}={HttpUtility.UrlEncode(Format(property, item))}";
			}

			yield break;
		}

		yield return $"{name}={HttpUtility.UrlEncode(Format(property, value))}";
	}

	/// <summary>
	/// Formats a single query parameter value culture-invariantly, so the wire format never
	/// depends on the locale of the host producing the request.
	/// </summary>
	/// <exception cref="ArgumentException">
	/// The value is a complex object with no meaningful query string representation. Serialising
	/// it would silently emit its type name, so it is rejected at the call site instead.
	/// </exception>
	private static string Format(PropertyInfo property, object value) =>
		value switch
		{
			string s => s,
			bool b => b ? "true" : "false",
			char c => c.ToString(),
			DateTime d => d.ToString("O", CultureInfo.InvariantCulture),
			DateTimeOffset d => d.ToString("O", CultureInfo.InvariantCulture),
			DateOnly d => d.ToString("O", CultureInfo.InvariantCulture),
			TimeOnly t => t.ToString("O", CultureInfo.InvariantCulture),
			Uri u => u.ToString(),
			IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
			_ => throw new ArgumentException(
				$"Property '{property.DeclaringType?.Name}.{property.Name}' of type "
					+ $"'{value.GetType().Name}' cannot be converted to a query parameter. "
					+ "Only strings, booleans, chars, URIs and formattable values "
					+ "(numbers, dates, GUIDs, enums) are supported.",
				property.Name
			),
		};

	public static Task<HttpResponseMessage> GetAsJsonAsync(
		this HttpClient client,
		string requestUri,
		object obj
	) => client.GetAsync(requestUri + ConvertToQueryParameters(obj));
}
