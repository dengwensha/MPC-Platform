using System;
using System.Threading.Tasks;
using MPC.Contracts;
using Xunit;

namespace MPC.Worker.Tests;

public sealed class ResourceFailureTests
{
    [Fact]
    public async Task ManagedOomProducesDedicatedExit()
    {
        Assert.Equal(ResourceFailure.MemoryExitCode,
            await WorkerProcessRunner.ObserveResourceFailureAsync(
                () => throw new OutOfMemoryException("private source text")));
    }

    [Fact]
    public async Task InsufficientStackProducesDedicatedExit()
    {
        Assert.Equal(ResourceFailure.StackExitCode,
            await WorkerProcessRunner.ObserveResourceFailureAsync(
                () => Task.FromException<int>(new InsufficientExecutionStackException())));
    }

    [Fact]
    public async Task UnrelatedFailureIsNotRelabeled()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            WorkerProcessRunner.ObserveResourceFailureAsync(
                () => Task.FromException<int>(new InvalidOperationException())));
        Assert.Equal(0, await WorkerProcessRunner.ObserveResourceFailureAsync(() => Task.FromResult(0)));
        Assert.Null(ResourceFailure.CodeForExit(0));
        Assert.Null(ResourceFailure.CodeForExit(3));
    }

    [Theory]
    [InlineData(ResourceFailure.MemoryExitCode, ResourceFailure.MemoryCode)]
    [InlineData(ResourceFailure.StackExitCode, ResourceFailure.StackCode)]
    public void StableMessagesContainReference(int exitCode, string code)
    {
        Assert.Equal(code, ResourceFailure.CodeForExit(exitCode));
        Assert.Contains(code, ResourceFailure.EnglishMessage(code));
        Assert.Contains(code, ResourceFailure.TurkishMessage(code));
        Assert.True(ResourceFailure.IsKnownCode(code));
    }
}
