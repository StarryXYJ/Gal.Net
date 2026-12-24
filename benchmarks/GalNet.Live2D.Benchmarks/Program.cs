using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Environments;
using BenchmarkDotNet.Jobs;
using BenchmarkDotNet.Running;
using GalNet.Live2D.Benchmarks;

if (args is ["--verify"])
{
    var show = new Live2DShowBenchmark();
    try { show.Setup(); show.PrepareShow(); show.ShowFirstVisibleFrame(); show.CleanupShow(); }
    finally { show.Dispose(); }
    var frames = new Live2DFrameBenchmark();
    try { frames.Setup(); frames.DeliverThirtyFrames(); }
    finally { frames.Dispose(); }
    Console.WriteLine("Verified packed model show, visible pixels, 30 frames and cleanup.");
    return;
}

if (!args.Contains("--artifacts", StringComparer.Ordinal))
{
    Console.Error.WriteLine("Pass --artifacts output/<directory> for benchmark reports.");
    Environment.ExitCode = 1;
    return;
}

var config = DefaultConfig.Instance.AddJob(Job.Default
    .WithRuntime(CoreRuntime.Core10_0).WithLaunchCount(1).WithWarmupCount(3).WithIterationCount(6)
    .WithInvocationCount(1).WithUnrollFactor(1).DontEnforcePowerPlan().WithId("Live2D"));
var summaries = BenchmarkSwitcher.FromAssembly(typeof(Live2DShowBenchmark).Assembly).Run(args, config).ToArray();
if (summaries.Length == 0 || summaries.Any(summary => summary.HasCriticalValidationErrors ||
        summary.Reports.Length == 0 || summary.Reports.Any(report => !report.Success)))
    Environment.ExitCode = 1;
