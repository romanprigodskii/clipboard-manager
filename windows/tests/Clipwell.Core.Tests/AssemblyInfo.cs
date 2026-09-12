// L (the string table) is process-global, so tests that switch language must
// not run next to each other.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
