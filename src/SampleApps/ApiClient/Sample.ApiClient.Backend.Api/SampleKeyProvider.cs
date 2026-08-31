using LSCore.Auth.Key.Contracts;

namespace Sample.ApiClient.Backend.Api;

public class SampleKeyProvider : ILSCoreAuthKeyProvider
{
	public bool IsValidKey(string key) => key == "ThisIsFirstValidKey";
}
