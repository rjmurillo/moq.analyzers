using Verifier = Moq.Analyzers.Test.Helpers.AnalyzerVerifier<Moq.Analyzers.ReturnsAsyncShouldBeUsedForAsyncMethodsAnalyzer>;

namespace Moq.Analyzers.Test;

public class ReturnsAsyncShouldBeUsedForAsyncMethodsAnalyzerTests(ITestOutputHelper output)
{
    public static IEnumerable<object[]> TestData()
    {
        // Valid patterns that should NOT trigger the analyzer
        IEnumerable<object[]> valid = new object[][]
        {
            // Correct usage with ReturnsAsync
            ["""new Mock<AsyncClient>().Setup(c => c.GetAsync()).ReturnsAsync("value");"""],
            ["""new Mock<AsyncClient>().Setup(c => c.GetValueTaskAsync()).ReturnsAsync("value");"""],

            // Correct usage with Returns and sync lambda
            ["""new Mock<AsyncClient>().Setup(c => c.GetAsync()).Returns(() => Task.FromResult("value"));"""],
            ["""new Mock<AsyncClient>().Setup(c => c.DoAsync()).Returns(() => Task.CompletedTask);"""],
            ["""new Mock<AsyncClient>().Setup(c => c.GetValueTaskAsync()).Returns(() => ValueTask.FromResult("value"));"""],
            ["""new Mock<AsyncClient>().Setup(c => c.DoValueTaskAsync()).Returns(() => ValueTask.CompletedTask);"""],

            // Non-async methods should not be affected
            ["""new Mock<AsyncClient>().Setup(c => c.GetSync()).Returns("value");"""],
            ["""new Mock<AsyncClient>().Setup(c => c.GetSync()).Returns(() => "value");"""],

            // Setup without Returns call should not be affected
            ["""new Mock<AsyncClient>().Setup(c => c.GetAsync());"""],

            // Parenthesized Setup with ReturnsAsync (valid)
            ["""(new Mock<AsyncClient>().Setup(c => c.GetAsync())).ReturnsAsync("value");"""],

            // Double-parenthesized Setup with ReturnsAsync (valid)
            ["""((new Mock<AsyncClient>().Setup(c => c.GetAsync()))).ReturnsAsync("value");"""],

            // Same method name on a non-Moq type must still be rejected by the symbol check
            ["""new CustomReturns().Returns(async () => "value");"""],

            // ReturnsAsync cannot replace a lambda that awaits (https://github.com/rjmurillo/moq.analyzers/issues/1504)
            ["""new Mock<AsyncClient>().Setup(c => c.GetAsync()).Returns(async () => { await Task.Yield(); return "value"; });"""],
            ["""new Mock<AsyncClient>().Setup(c => c.GetAsync()).Returns(async () => await Task.FromResult("value"));"""],
            ["""new Mock<AsyncClient>().Setup(c => c.DoAsync()).Returns(async () => await Task.Yield());"""],
            ["""new Mock<AsyncClient>().Setup(c => c.GetValueTaskAsync()).Returns(async () => { await Task.Yield(); return "value"; });"""],
            ["""new Mock<AsyncClient>().Setup(c => c.DoValueTaskAsync()).Returns(async () => await Task.Yield());"""],
            ["""new Mock<AsyncClient>().Setup(c => c.GetAsync()).Callback(() => { }).Returns(async () => { await Task.Yield(); return "value"; });"""],

            // await foreach and await using also await
            ["""new Mock<AsyncClient>().Setup(c => c.DoAsync()).Returns(async () => { await foreach (int item in new AsyncItems()) { } });"""],
            ["""new Mock<AsyncClient>().Setup(c => c.DoAsync()).Returns(async () => { await using AsyncItems items = new(); });"""],
            ["""new Mock<AsyncClient>().Setup(c => c.DoAsync()).Returns(async () => { await using (new AsyncItems()) { } });"""],
        }.WithNamespaces().WithMoqReferenceAssemblyGroups();

        // Invalid patterns that SHOULD trigger the analyzer
        IEnumerable<object[]> invalid = new object[][]
        {
            // Async lambda in Returns for Task<T> method
            ["""new Mock<AsyncClient>().Setup(c => c.GetAsync()).{|Moq1206:Returns(async () => "value")|};"""],

            // Async lambda in Returns for Task method
            ["""new Mock<AsyncClient>().Setup(c => c.DoAsync()).{|Moq1206:Returns(async () => { })|};"""],

            // Async lambda in Returns for ValueTask<T> method
            ["""new Mock<AsyncClient>().Setup(c => c.GetValueTaskAsync()).{|Moq1206:Returns(async () => "value")|};"""],

            // Async lambda in Returns for ValueTask method
            ["""new Mock<AsyncClient>().Setup(c => c.DoValueTaskAsync()).{|Moq1206:Returns(async () => { })|};"""],

            // Callback chained before Returns should still detect the Setup call
            ["""new Mock<AsyncClient>().Setup(c => c.GetAsync()).Callback(() => { }).{|Moq1206:Returns(async () => "value")|};"""],

            // Parenthesized Setup with async Returns (invalid)
            ["""(new Mock<AsyncClient>().Setup(c => c.GetAsync())).{|Moq1206:Returns(async () => "value")|};"""],

            // Double-parenthesized Setup with async Returns (invalid)
            ["""((new Mock<AsyncClient>().Setup(c => c.GetAsync()))).{|Moq1206:Returns(async () => "value")|};"""],

            // An await that belongs to a nested function does not make the outer lambda await
            ["""new Mock<AsyncClient>().Setup(c => c.GetAsync()).{|Moq1206:Returns(async () => { Func<Task> nested = async () => await Task.Yield(); return "value"; })|};"""],
            ["""new Mock<AsyncClient>().Setup(c => c.GetAsync()).{|Moq1206:Returns(async () => { Func<Task> nested = async delegate { await Task.Yield(); }; return "value"; })|};"""],
            ["""new Mock<AsyncClient>().Setup(c => c.GetAsync()).{|Moq1206:Returns(async () => { async Task Nested() => await Task.Yield(); return "value"; })|};"""],
        }.WithNamespaces().WithMoqReferenceAssemblyGroups();

        return valid.Concat(invalid);
    }

    // Delegate-typed async lambdas cause overload resolution failure in Roslyn.
    // The analyzer must fall back to CandidateSymbols to detect Returns usage.
    public static IEnumerable<object[]> DelegateOverloadTestData()
    {
        IEnumerable<object[]> data = new object[][]
        {
            // Async delegate lambda in Returns for Task<T> method with parameter (should flag)
            ["""new Mock<AsyncClient>().Setup(c => c.ProcessAsync(It.IsAny<string>())).{|Moq1206:Returns(async (string x) => x)|};"""],

            // The same delegate lambda with an await (should not flag)
            ["""new Mock<AsyncClient>().Setup(c => c.ProcessAsync(It.IsAny<string>())).Returns(async (string x) => { await Task.Yield(); return x; });"""],
        };

        return data.WithNamespaces().WithMoqReferenceAssemblyGroups();
    }

    [Theory]
    [MemberData(nameof(TestData))]
    public async Task ShouldAnalyzeReturnsAsyncUsage(string referenceAssemblyGroup, string @namespace, string mock)
    {
        string source =
            $$"""
              {{@namespace}}

              public class AsyncClient
              {
                  public virtual Task DoAsync() => Task.CompletedTask;
                  public virtual Task<string> GetAsync() => Task.FromResult(string.Empty);
                  public virtual ValueTask DoValueTaskAsync() => ValueTask.CompletedTask;
                  public virtual ValueTask<string> GetValueTaskAsync() => ValueTask.FromResult(string.Empty);
                  public virtual string GetSync() => string.Empty;
              }

              public class AsyncItems : IAsyncDisposable
              {
                  public async IAsyncEnumerator<int> GetAsyncEnumerator()
                  {
                      await Task.Yield();
                      yield return 1;
                  }

                  public ValueTask DisposeAsync() => ValueTask.CompletedTask;
              }

              public class CustomReturns
              {
                  public void Returns(Func<Task<string>> value)
                  {
                  }
              }

              internal class UnitTest
              {
                  private void Test()
                  {
                      {{mock}}
                  }
              }
              """;

        output.WriteLine(source);

        await Verifier.VerifyAnalyzerAsync(
                source,
                referenceAssemblyGroup);
    }

    [Theory]
    [MemberData(nameof(DelegateOverloadTestData))]
    public async Task ShouldAnalyzeAsyncDelegateLambdaInReturns(string referenceAssemblyGroup, string @namespace, string mock)
    {
        string source =
            $$"""
              {{@namespace}}

              public class AsyncClient
              {
                  public virtual Task DoAsync() => Task.CompletedTask;
                  public virtual Task<string> GetAsync() => Task.FromResult(string.Empty);
                  public virtual ValueTask DoValueTaskAsync() => ValueTask.CompletedTask;
                  public virtual ValueTask<string> GetValueTaskAsync() => ValueTask.FromResult(string.Empty);
                  public virtual string GetSync() => string.Empty;
                  public virtual Task<string> ProcessAsync(string input) => Task.FromResult(input);
              }

              internal class UnitTest
              {
                  private void Test()
                  {
                      {{mock}}
                  }
              }
              """;

        output.WriteLine(source);

        await Verifier.VerifyAnalyzerAsync(
                source,
                referenceAssemblyGroup);
    }

    [Theory]
    [MemberData(nameof(DoppelgangerTestHelper.GetAllCustomMockData), MemberType = typeof(DoppelgangerTestHelper))]
    public async Task ShouldPassIfCustomMockClassIsUsed(string mockCode)
    {
        await Verifier.VerifyAnalyzerAsync(
            DoppelgangerTestHelper.CreateTestCode(mockCode),
            ReferenceAssemblyCatalog.Net100WithNewMoq);
    }
}
