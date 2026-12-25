using Xunit;

// The WebApplicationFactory tests share the application's process-wide hosting and
// localization state. Keep the complete test assembly sequential so concurrent
// host startups cannot race HostFactoryResolver's entry-point interception.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
