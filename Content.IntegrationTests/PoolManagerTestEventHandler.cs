namespace Content.IntegrationTests;

[SetUpFixture]
public sealed class PoolManagerTestEventHandler
{
    // This value is completely arbitrary.
    private static TimeSpan MaximumTotalTestingTimeLimit => TimeSpan.FromMinutes(20);
    private static TimeSpan HardStopTimeLimit => MaximumTotalTestingTimeLimit.Add(TimeSpan.FromMinutes(1));

    // Only the isolated runner for this exact discovered single test may pass its full selector.
    // The setup fixture is suite-scoped, so the runner must also use the exact same FQN filter.
    private const string ExtendedWatchdogSelectorVariable = "ARCANE_TEST_POOL_WATCHDOG_SELECTOR";
    private const string ExtendedWatchdogSelector =
        "Content.IntegrationTests.Tests._Arcane.Fishing.ControlledTexasBasicPayoutComponentTest.TenEarnedPaidMudwaterRunsApplyOriginalBlueprintAndLatePlayerCollectsPaidFloatRig";

    [OneTimeSetUp]
    public void Setup()
    {
        var extended = string.Equals(Environment.GetEnvironmentVariable(ExtendedWatchdogSelectorVariable),
            ExtendedWatchdogSelector, StringComparison.Ordinal);
        var maximumTotalTestingTimeLimit = extended ? TimeSpan.FromMinutes(119) : MaximumTotalTestingTimeLimit;
        var hardStopTimeLimit = extended ? TimeSpan.FromMinutes(120) : HardStopTimeLimit;
        TestContext.Progress.WriteLine($"{nameof(PoolManagerTestEventHandler)}: watchdog graceful={maximumTotalTestingTimeLimit.TotalMinutes}min hard={hardStopTimeLimit.TotalMinutes}min selector={(extended ? ExtendedWatchdogSelector : "default")}");

        PoolManager.Startup();
        // If the tests seem to be stuck, we try to end it semi-nicely
        _ = Task.Delay(maximumTotalTestingTimeLimit).ContinueWith(_ =>
        {
            // This can and probably will cause server/client pairs to shut down MID test, and will lead to really confusing test failures.
            TestContext.Error.WriteLine($"\n\n{nameof(PoolManagerTestEventHandler)}: ERROR: Tests are taking too long. Shutting down all tests. This may lead to weird failures/exceptions.\n\n");
            PoolManager.Shutdown();
        });

        // If ending it nicely doesn't work within a minute, we do something a bit meaner.
        _ = Task.Delay(hardStopTimeLimit).ContinueWith(_ =>
        {
            var deathReport = PoolManager.DeathReport();
            Environment.FailFast($"Tests took way too ;\n Death Report:\n{deathReport}");
        });

        Assert.That(StartupErrorsTest.IsMinimalStartupSmokeFailed, Is.False);
    }

    [OneTimeTearDown]
    public void TearDown()
    {
        PoolManager.Shutdown();
    }
}
