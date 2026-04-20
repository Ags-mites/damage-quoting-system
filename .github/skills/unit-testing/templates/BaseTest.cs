/*
 * BaseTest.cs — Plantilla de referencia para pruebas backend en .NET 8+
 * Ubicación sugerida de salida: backend/tests/UnitTests/
 *
 * Objetivo:
 * - Estandarizar pruebas con patrón AAA
 * - Usar xUnit + Moq
 * - Mantener estilo de File-scoped namespaces y Primary Constructors
 */

namespace UnitTests.Templates;

using Moq;
using Xunit;

public abstract class BaseTest<TSut>() where TSut : class
{
    protected MockRepository Mocks { get; } = new(MockBehavior.Strict);

    protected abstract TSut CreateSut();
}

public interface IFeatureRepository
{
    Task<bool> ExistsByUidAsync(string uid, CancellationToken ct);
    Task<Feature> CreateAsync(Feature feature, CancellationToken ct);
}

public sealed class Feature
{
    public required string Uid { get; init; }
    public required string Name { get; init; }
}

public sealed class CreateFeatureRequest
{
    public required string Uid { get; init; }
    public required string Name { get; init; }
}

public sealed class FeatureService(IFeatureRepository repository)
{
    public async Task<Feature> CreateAsync(CreateFeatureRequest request, CancellationToken ct = default)
    {
        var exists = await repository.ExistsByUidAsync(request.Uid, ct);
        if (exists)
        {
            throw new InvalidOperationException("Feature already exists");
        }

        return await repository.CreateAsync(new Feature
        {
            Uid = request.Uid,
            Name = request.Name
        }, ct);
    }
}

public sealed class FeatureServiceTests() : BaseTest<FeatureService>
{
    private readonly Mock<IFeatureRepository> _repository = new();

    protected override FeatureService CreateSut() => new(_repository.Object);

    [Fact]
    public async Task CreateAsync_WithValidRequest_ReturnsCreatedFeature()
    {
        // Arrange
        var sut = CreateSut();
        var request = new CreateFeatureRequest
        {
            Uid = "feature-001",
            Name = "Feature Demo"
        };

        _repository
            .Setup(x => x.ExistsByUidAsync(request.Uid, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        _repository
            .Setup(x => x.CreateAsync(It.IsAny<Feature>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Feature feature, CancellationToken _) => feature);

        // Act
        var result = await sut.CreateAsync(request);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(request.Uid, result.Uid);
        Assert.Equal(request.Name, result.Name);
        _repository.Verify(x => x.CreateAsync(It.IsAny<Feature>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CreateAsync_WhenUidAlreadyExists_ThrowsInvalidOperationException()
    {
        // Arrange
        var sut = CreateSut();
        var request = new CreateFeatureRequest
        {
            Uid = "feature-duplicated",
            Name = "Duplicated"
        };

        _repository
            .Setup(x => x.ExistsByUidAsync(request.Uid, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        // Act
        var act = () => sut.CreateAsync(request);

        // Assert
        await Assert.ThrowsAsync<InvalidOperationException>(act);
        _repository.Verify(x => x.CreateAsync(It.IsAny<Feature>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}