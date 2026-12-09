using NexusDesk.SharedKernel.Results;

namespace NexusDesk.SharedKernel.UnitTests;

public class ResultTests
{
    private static readonly Error SampleError = Error.Conflict("Test.Conflict", "Something conflicts.");

    [Fact]
    public void Success_HasValueAndNoError()
    {
        Result<int> result = 42;

        Assert.True(result.IsSuccess);
        Assert.Equal(42, result.Value);
        Assert.Null(result.Error);
    }

    [Fact]
    public void Failure_HasErrorAndNoValue()
    {
        Result<int> result = SampleError;

        Assert.True(result.IsFailure);
        Assert.Equal(SampleError, result.Error);
        Assert.Throws<InvalidOperationException>(() => result.Value);
    }

    [Fact]
    public void NonGenericResult_ImplicitlyConvertsFromError()
    {
        Result result = SampleError;

        Assert.True(result.IsFailure);
        Assert.Equal(ErrorType.Conflict, result.Error!.Type);
    }
}
