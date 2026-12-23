using NUnit.Framework;

// Fixtures use separate workspaces. Cases in one fixture can share mutable inputs
[assembly: Parallelizable(ParallelScope.Fixtures)]
[assembly: LevelOfParallelism(4)]
