using Xunit;

// Every test initializes and quits SDL's video subsystem, which is process-wide.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
