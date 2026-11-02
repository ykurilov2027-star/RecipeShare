using Xunit;

namespace RecipeShare.Tests.Integration;

[CollectionDefinition("RecipeShare integration tests", DisableParallelization = true)]
public sealed class IntegrationTestCollection
    : ICollectionFixture<RecipeShareWebApplicationFactory>;
