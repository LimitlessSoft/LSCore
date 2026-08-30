using BenchmarkDotNet.Attributes;
using LSCore.Auth.UserPass.Domain;

namespace LSCore.Benchmarks;

/// <summary>
/// What the BCrypt work factor actually costs. Every increment doubles the work, so this is the
/// table the work-factor decision should be made from: the number here is paid on every login and
/// on every password change, on the request thread.
///
/// <para>
/// The default is 12. Verification costs the same as hashing, because the stored hash carries the
/// work factor it was produced with.
/// </para>
/// </summary>
public class PasswordHashingBenchmarks
{
	private const string Password = "correct horse battery staple";

	[Params(8, 9, 10, 11, 12)]
	public int WorkFactor { get; set; } = 12;

	private string _hash = string.Empty;

	[GlobalSetup]
	public void Setup() => _hash = LSCoreAuthUserPassHelpers.HashPassword(Password, WorkFactor);

	[Benchmark]
	public string Hash() => LSCoreAuthUserPassHelpers.HashPassword(Password, WorkFactor);

	[Benchmark]
	public bool Verify() => BCrypt.Net.BCrypt.EnhancedVerify(Password, _hash);
}
