using Moq;
using StockPilot.Application.Finance.Commands;
using StockPilot.Application.Finance.Interfaces;

namespace StockPilot.Tests.Finance;

public sealed class ProfitCommandServiceTests
{
    private readonly Mock<IProfitWriteRepository> _repository;
    private readonly ProfitCommandService _service;

    private readonly AuditActor _actor =
        new("user-123", "admin@example.com");

    public ProfitCommandServiceTests()
    {
        _repository = new Mock<IProfitWriteRepository>();

        _service = new ProfitCommandService(
            _repository.Object);
    }

    [Fact]
    public async Task AddExpenseAsync_ValidExpense_ReturnsSuccess()
    {
        // Arrange
        var command = new AddExpenseCommand(
            new DateOnly(2026, 12, 1),
            "Electricity bill",
            500m);

        _repository
            .Setup(r => r.InsertExpenseAsync(
                command,
                _actor,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(ProfitCommandResult.Success);

        // Act
        var result = await _service.AddExpenseAsync(
            command,
            _actor,
            CancellationToken.None);

        // Assert
        Assert.Equal(ProfitCommandResult.Success, result);

        _repository.Verify(
            r => r.InsertExpenseAsync(
                command,
                _actor,
                It.IsAny<CancellationToken>()),
            Times.Once());
    }

    [Theory]
    [InlineData(-500)]
    [InlineData(-1)]
    [InlineData(0)]
    public async Task AddExpenseAsync_InvalidAmount_ThrowsArgumentException(
    int amount)
    {
        // Arrange
        var command = new AddExpenseCommand(
            new DateOnly(2026, 12, 1),
            "Electricity bill",
            amount);

        // Act and Assert
        var exception = await Assert.ThrowsAsync<ArgumentException>(
            () => _service.AddExpenseAsync(
                command,
                _actor,
                CancellationToken.None));

        Assert.Equal(
            "Enter a positive expense with up to two decimal places.",
            exception.Message);

        _repository.Verify(
            r => r.InsertExpenseAsync(
                It.IsAny<AddExpenseCommand>(),
                It.IsAny<AuditActor>(),
                It.IsAny<CancellationToken>()),
            Times.Never());
    }

    [Fact]
    public async Task AddExpenseAsync_TooManyDecimalPlaces_ThrowsArgumentException()
    {
        // Arrange
        var command = new AddExpenseCommand(
            new DateOnly(2026, 12, 1),
            "Office supplies",
            100.555m);

        // Act and Assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => _service.AddExpenseAsync(
                command,
                _actor,
                CancellationToken.None));

        _repository.Verify(
            r => r.InsertExpenseAsync(
                It.IsAny<AddExpenseCommand>(),
                It.IsAny<AuditActor>(),
                It.IsAny<CancellationToken>()),
            Times.Never());
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("   ")]
    public async Task AddExpenseAsync_InvalidDescription_ThrowsArgumentException(
    string description)
    {
        // Arrange
        var command = new AddExpenseCommand(
            new DateOnly(2026, 12, 1),
            description,
            500m);

        // Act and Assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => _service.AddExpenseAsync(
                command,
                _actor,
                CancellationToken.None));

        _repository.Verify(
            r => r.InsertExpenseAsync(
                It.IsAny<AddExpenseCommand>(),
                It.IsAny<AuditActor>(),
                It.IsAny<CancellationToken>()),
            Times.Never());
    }
    [Theory]
    [InlineData("products")]
    [InlineData("lines")]
    public async Task SetCostAsync_ValidCost_ReturnsSuccess(
    string scope)
    {
        // Arrange
        var command = new SetCostCommand(
            scope,
            1,
            25.50m,
            20.00m);

        _repository
            .Setup(r => r.UpdateUnitCostAsync(
                command,
                _actor,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(ProfitCommandResult.Success);

        // Act
        var result = await _service.SetCostAsync(
            command,
            _actor,
            CancellationToken.None);

        // Assert
        Assert.Equal(ProfitCommandResult.Success, result);

        _repository.Verify(
            r => r.UpdateUnitCostAsync(
                command,
                _actor,
                It.IsAny<CancellationToken>()),
            Times.Once());
    }
    [Fact]
    public async Task SetCostAsync_ZeroCost_ReturnsSuccess()
    {
        // Arrange
        var command = new SetCostCommand(
            "products",
            1,
            0m,
            10m);

        _repository
            .Setup(r => r.UpdateUnitCostAsync(
                command,
                _actor,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(ProfitCommandResult.Success);

        // Act
        var result = await _service.SetCostAsync(
            command,
            _actor,
            CancellationToken.None);

        // Assert
        Assert.Equal(ProfitCommandResult.Success, result);

        _repository.Verify(
            r => r.UpdateUnitCostAsync(
                command,
                _actor,
                It.IsAny<CancellationToken>()),
            Times.Once());
    }

    [Fact]
    public async Task SetCostAsync_NegativeCost_ThrowsArgumentException()
    {
        // Arrange
        var command = new SetCostCommand(
            "products",
            1,
            -25m,
            20m);

        // Act and Assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => _service.SetCostAsync(
                command,
                _actor,
                CancellationToken.None));

        _repository.Verify(
            r => r.UpdateUnitCostAsync(
                It.IsAny<SetCostCommand>(),
                It.IsAny<AuditActor>(),
                It.IsAny<CancellationToken>()),
            Times.Never());
    }

    [Fact]
    public async Task SetCostAsync_InvalidPrecision_ThrowsArgumentException()
    {
        // Arrange
        var command = new SetCostCommand(
            "products",
            1,
            25.555m,
            20m);

        // Act and Assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => _service.SetCostAsync(
                command,
                _actor,
                CancellationToken.None));

        _repository.Verify(
            r => r.UpdateUnitCostAsync(
                It.IsAny<SetCostCommand>(),
                It.IsAny<AuditActor>(),
                It.IsAny<CancellationToken>()),
            Times.Never());
    }

    [Fact]
    public async Task SetCostAsync_InvalidScope_ReturnsNotFound()
    {
        // Arrange
        var command = new SetCostCommand(
            "customers",
            1,
            25m,
            20m);

        // Act
        var result = await _service.SetCostAsync(
            command,
            _actor,
            CancellationToken.None);

        // Assert
        Assert.Equal(ProfitCommandResult.NotFound, result);

        _repository.Verify(
            r => r.UpdateUnitCostAsync(
                It.IsAny<SetCostCommand>(),
                It.IsAny<AuditActor>(),
                It.IsAny<CancellationToken>()),
            Times.Never());
    }

    [Fact]
    public async Task SetCostAsync_MissingProduct_ReturnsNotFound()
    {
        // Arrange
        var command = new SetCostCommand(
            "products",
            999,
            25m,
            20m);

        _repository
            .Setup(r => r.UpdateUnitCostAsync(
                command,
                _actor,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(ProfitCommandResult.NotFound);

        // Act
        var result = await _service.SetCostAsync(
            command,
            _actor,
            CancellationToken.None);

        // Assert
        Assert.Equal(ProfitCommandResult.NotFound, result);

        _repository.Verify(
            r => r.UpdateUnitCostAsync(
                command,
                _actor,
                It.IsAny<CancellationToken>()),
            Times.Once());
    }
    [Fact]
    public async Task SetCostAsync_ConcurrencyConflict_ReturnsConflict()
    {
        // Arrange
        var command = new SetCostCommand(
            "products",
            1,
            30m,
            20m);

        _repository
            .Setup(r => r.UpdateUnitCostAsync(
                command,
                _actor,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(ProfitCommandResult.Conflict);

        // Act
        var result = await _service.SetCostAsync(
            command,
            _actor,
            CancellationToken.None);

        // Assert
        Assert.Equal(ProfitCommandResult.Conflict, result);

        _repository.Verify(
            r => r.UpdateUnitCostAsync(
                command,
                _actor,
                It.IsAny<CancellationToken>()),
            Times.Once());
    }
    [Theory]
    [InlineData(ProfitCommandResult.Success)]
    [InlineData(ProfitCommandResult.NotFound)]
    [InlineData(ProfitCommandResult.Conflict)]
    public async Task VoidExpenseAsync_ReturnsRepositoryResult(
    ProfitCommandResult expectedResult)
    {
        // Arrange
        var command = new VoidExpenseCommand(1);

        _repository
            .Setup(r => r.VoidExpenseAsync(
                command,
                _actor,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(expectedResult);

        // Act
        var result = await _service.VoidExpenseAsync(
            command,
            _actor,
            CancellationToken.None);

        // Assert
        Assert.Equal(expectedResult, result);

        _repository.Verify(
            r => r.VoidExpenseAsync(
                command,
                _actor,
                It.IsAny<CancellationToken>()),
            Times.Once());
    }
}