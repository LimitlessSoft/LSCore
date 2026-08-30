using System.Net;

namespace LSCore.TestKit.Http;

/// <summary>
/// An <see cref="HttpMessageHandler"/> that records every request and answers from a script
/// instead of the network. This is how the API client's request URIs, headers and status-code
/// handling get asserted without a server.
///
/// <code>
/// var handler = RecordingHttpMessageHandler.RespondingWith(HttpStatusCode.OK, "{}");
/// // ... drive the client ...
/// handler.Requests.Single().RequestUri!.PathAndQuery.ShouldBe("/items?Id=1&amp;Id=2");
/// </code>
/// </summary>
public sealed class RecordingHttpMessageHandler(
	Func<HttpRequestMessage, HttpResponseMessage> responder
) : HttpMessageHandler
{
	private readonly List<HttpRequestMessage> _requests = [];
	private readonly List<string?> _bodies = [];

	/// <summary>Requests seen, in order.</summary>
	public IReadOnlyList<HttpRequestMessage> Requests => _requests;

	/// <summary>
	/// The request bodies, in the same order as <see cref="Requests"/>. Read here rather than off
	/// the request, whose content stream is not replayable once the client has sent it.
	/// </summary>
	public IReadOnlyList<string?> Bodies => _bodies;

	public HttpRequestMessage LastRequest => _requests[^1];

	/// <summary>Answers every request with the same status and body.</summary>
	public static RecordingHttpMessageHandler RespondingWith(
		HttpStatusCode statusCode,
		string? content = null,
		string mediaType = "application/json"
	) =>
		new(_ => new HttpResponseMessage(statusCode)
		{
			Content =
				content == null
					? null
					: new StringContent(content, System.Text.Encoding.UTF8, mediaType),
		});

	/// <summary>Answers with each status in turn, so a retry or a sequence can be scripted.</summary>
	public static RecordingHttpMessageHandler RespondingWith(params HttpStatusCode[] statusCodes)
	{
		var index = 0;
		return new RecordingHttpMessageHandler(_ => new HttpResponseMessage(
			statusCodes[Math.Min(index++, statusCodes.Length - 1)]
		));
	}

	protected override async Task<HttpResponseMessage> SendAsync(
		HttpRequestMessage request,
		CancellationToken cancellationToken
	)
	{
		_requests.Add(request);
		_bodies.Add(
			request.Content == null
				? null
				: await request.Content.ReadAsStringAsync(cancellationToken)
		);

		var response = responder(request);
		response.RequestMessage = request;
		return response;
	}
}
