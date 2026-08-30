using System.Reflection;
using Shouldly;
using Xunit;

namespace LSCore.Exceptions.Tests;

public class ExceptionTypeTests
{
	public static TheoryData<Type> AllTypes =>
		[
			typeof(LSCoreForbiddenException),
			typeof(LSCoreUnauthenticatedException),
			typeof(LSCoreBadRequestException),
			typeof(LSCoreNotFoundException),
			typeof(LSCoreInternalException),
		];

	[Theory]
	[MemberData(nameof(AllTypes))]
	public void Type_derives_from_exception_and_is_public_and_open_for_subclassing(Type type)
	{
		type.IsSubclassOf(typeof(Exception)).ShouldBeTrue();
		type.IsPublic.ShouldBeTrue();
		type.IsSealed.ShouldBeFalse();
		type.Namespace.ShouldBe("LSCore.Exceptions");
	}

	[Theory]
	[MemberData(nameof(AllTypes))]
	public void Constructor_without_a_message_produces_the_default_dotnet_message(Type type)
	{
		var exception = (Exception)Activator.CreateInstance(type)!;

		exception.Message.ShouldBe($"Exception of type '{type.FullName}' was thrown.");
		exception.InnerException.ShouldBeNull();
	}

	[Theory]
	[MemberData(nameof(AllTypes))]
	public void Constructor_with_a_message_keeps_it_verbatim(Type type)
	{
		var exception = (Exception)Activator.CreateInstance(type, "a message")!;

		exception.Message.ShouldBe("a message");
		exception.InnerException.ShouldBeNull();
	}

	[Theory]
	[MemberData(nameof(AllTypes))]
	public void Constructor_surface_offers_no_inner_exception_overload(Type type)
	{
		// Pinning a gap rather than a behaviour: without a (string, Exception) overload the cause
		// of a failure cannot be carried along, so a repository or HTTP error rethrown as an
		// LSCore exception loses its stack trace. Delete this test when the overload is added.
		var constructors = type.GetConstructors(BindingFlags.Public | BindingFlags.Instance);

		constructors.Length.ShouldBe(2);
		constructors.ShouldContain(c => c.GetParameters().Length == 0);
		constructors.ShouldContain(c =>
			c.GetParameters().Length == 1 && c.GetParameters()[0].ParameterType == typeof(string)
		);
		constructors.ShouldNotContain(c =>
			c.GetParameters().Any(p => p.ParameterType == typeof(Exception))
		);
	}

	[Theory]
	[MemberData(nameof(AllTypes))]
	public void Constructor_with_a_null_message_falls_back_to_the_default_message(Type type)
	{
		var exception = (Exception)Activator.CreateInstance(type, [null])!;

		exception.Message.ShouldBe($"Exception of type '{type.FullName}' was thrown.");
	}

	[Fact]
	public void The_five_types_are_the_whole_public_surface_of_the_assembly()
	{
		var exported = typeof(LSCoreNotFoundException).Assembly.GetExportedTypes();

		exported.Length.ShouldBe(5);
		exported.ShouldAllBe(t => t.IsSubclassOf(typeof(Exception)));
	}
}
