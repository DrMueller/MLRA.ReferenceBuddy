#if DEBUG
using System.Reflection;
using Xunit;

namespace Mmu.Mlra.ReferenceBuddy.UnitTests;

public class AnalyzerExceptionDebuggingSmokeTests
{
    [Fact]
    public void CallbackRethrowsTheOriginalExceptionWithItsStackTrace()
    {
        var wrapper = typeof(Analyzer).GetMethod("WithExceptionDebugging", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(wrapper);

        var failure = new InvalidOperationException("ReferenceBuddy smoke", new Exception("inner smoke"));
        var callback = Assert.IsType<Action<CancellationToken>>(wrapper.MakeGenericMethod(typeof(CancellationToken)).Invoke(null,
            new object[] { "TrackTestOnlyUsage", (Func<CancellationToken, CancellationToken>)(token => token), (Action<CancellationToken>)(_ => ThrowFromCallback(failure)) }));

        var rethrown = Assert.Throws<InvalidOperationException>(() => callback(CancellationToken.None));
        Assert.Same(failure, rethrown);
        Assert.Contains(nameof(ThrowFromCallback), rethrown.StackTrace);
        Assert.Contains("inner smoke", rethrown.ToString());
    }

    private static void ThrowFromCallback(Exception exception)
    {
        throw exception;
    }
}
#endif