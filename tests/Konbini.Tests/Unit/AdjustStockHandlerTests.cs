using Konbini.Api.Features.Common.Abstractions;
using Konbini.Api.Features.Products.Commands;
using Konbini.Api.Features.Products.Models;
using Konbini.Api.Features.Products.Repositories;
using Xunit;

namespace Konbini.Tests.Unit;

/// <summary>
/// 條件式 UPDATE 的範圍判斷（0 ≤ stock + delta ≤ 999）在資料庫裡執行，假物件只模擬它的結果；
/// 實際的 SQL 與同時下單的情況靠 API 實測（Testcontainers 尚未導入）。
/// </summary>
public class AdjustStockHandlerTests
{
    private const int ProductId = 1;
    private const int AdminId = 7;

    [Theory]
    [InlineData(20, 23)]
    [InlineData(-3, 0)]                      // 剛好歸零
    [InlineData(996, Product.MaxStock)]      // 剛好到上限
    public async Task InRange_AdjustsAndReturnsUpdatedRow(int delta, int expected)
    {
        var products = new FakeProductRepository(stock: 3);

        var result = await Handle(delta, products);

        Assert.True(result.IsSuccess);
        Assert.Equal(expected, result.Value.Stock);
        Assert.Equal([(ProductId, delta, AdminId)], products.Adjusted);
    }

    [Theory]
    [InlineData(997)]   // 調整後 1000
    [InlineData(-4)]    // 調整後 -1
    public async Task OutOfRange_ReturnsConflictWithCurrentStock(int delta)
    {
        var products = new FakeProductRepository(stock: 3);

        var result = await Handle(delta, products);

        Assert.Equal(ErrorType.Conflict, result.Error?.Type);
        Assert.Equal("調整後的庫存須在 0 到 999 件之間（目前 3 件）", result.Error!.Errors["delta"]);
        Assert.Empty(products.Adjusted);
    }

    [Fact]
    public async Task Zero_ReturnsValidationError_WithoutUpdating()
    {
        var products = new FakeProductRepository(stock: 3);

        var result = await Handle(0, products);

        Assert.Equal(ErrorType.Validation, result.Error?.Type);
        Assert.Equal("調整數量不可為 0", result.Error!.Errors["delta"]);
        Assert.Equal(0, products.AdjustCalls);
    }

    [Theory]
    [InlineData(Product.MaxStock + 1)]
    [InlineData(-Product.MaxStock - 1)]
    [InlineData(int.MinValue)]   // Math.Abs 會溢位
    [InlineData(int.MaxValue)]
    public async Task DeltaBeyondLimit_ReturnsValidationError_WithoutUpdating(int delta)
    {
        var products = new FakeProductRepository(stock: 3);

        var result = await Handle(delta, products);

        Assert.Equal(ErrorType.Validation, result.Error?.Type);
        Assert.Equal("調整數量須在 -999 到 999 之間", result.Error!.Errors["delta"]);
        Assert.Equal(0, products.AdjustCalls);
    }

    [Theory]
    [InlineData(Product.MaxStock)]
    [InlineData(-Product.MaxStock)]
    public async Task DeltaAtLimit_ReachesRepository(int delta)
    {
        var products = new FakeProductRepository(stock: delta > 0 ? 0 : Product.MaxStock);

        var result = await Handle(delta, products);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, products.AdjustCalls);
    }

    [Fact]
    public async Task UnknownOrDeleted_ReturnsNotFound()
    {
        var products = new FakeProductRepository(stock: null);

        var result = await Handle(5, products);

        Assert.Equal(ErrorType.NotFound, result.Error?.Type);
    }

    [Fact]
    public async Task UnlistedProduct_CanBeAdjusted()
    {
        var products = new FakeProductRepository(stock: 0, isListed: false);

        var result = await Handle(10, products);

        Assert.True(result.IsSuccess);
        Assert.Equal(10, result.Value.Stock);
        Assert.False(result.Value.IsListed);
    }

    private static Task<Result<AdminProductDto>> Handle(int delta, FakeProductRepository products) =>
        new AdjustStockHandler(products).Handle(new AdjustStockCommand(ProductId, AdminId, delta), CancellationToken.None);

    /// <param name="stock">商品 ProductId 的庫存；null 表示不存在（或已軟刪除）。</param>
    private sealed class FakeProductRepository(int? stock, bool isListed = true) : IProductRepository
    {
        private int? _stock = stock;

        public int AdjustCalls { get; private set; }

        /// <summary>成功調整的（商品 Id, 增減量, 異動者）。</summary>
        public List<(int Id, int Delta, int ModifiedBy)> Adjusted { get; } = [];

        // 模擬資料庫的條件式 UPDATE：WHERE id = @id AND stock + @delta BETWEEN 0 AND 999
        public Task<bool> TryAdjustStockAsync(int id, int delta, int modifiedBy, CancellationToken ct)
        {
            AdjustCalls++;
            if (id != ProductId || _stock is not { } current || current + delta < 0 || current + delta > Product.MaxStock)
            {
                return Task.FromResult(false);
            }
            _stock = current + delta;
            Adjusted.Add((id, delta, modifiedBy));
            return Task.FromResult(true);
        }

        public Task<AdminProductDto?> GetAdminByIdAsync(int id, CancellationToken ct) =>
            Task.FromResult(id == ProductId && _stock is { } current
                ? new AdminProductDto(id, 1, "商品1", 100, current, isListed, DateTime.UtcNow)
                : null);

        public Task<Product?> GetForUpdateAsync(int id, CancellationToken ct) => throw new NotSupportedException();
        public Task<PagedResult<ProductDto>> GetListAsync(int type, IReadOnlyCollection<int> ids, PageRequest paging, CancellationToken ct) => throw new NotSupportedException();
        public Task<ProductDto?> GetByIdAsync(int id, CancellationToken ct) => throw new NotSupportedException();
        public Task<List<ProductDto>> GetRelatedAsync(int type, int excludeId, CancellationToken ct) => throw new NotSupportedException();
        public Task<PagedResult<ProductDto>> SearchAsync(string[] keywords, PageRequest paging, CancellationToken ct) => throw new NotSupportedException();
        public Task<PagedResult<AdminProductDto>> GetAdminListAsync(PageRequest paging, CancellationToken ct) => throw new NotSupportedException();
        public Task<Dictionary<int, ProductSnapshot>> GetSnapshotsAsync(IReadOnlyCollection<int> ids, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> TryDeductStockAsync(int id, int quantity, int? modifiedBy, CancellationToken ct) => throw new NotSupportedException();
        public Task RestockAsync(int id, int quantity, int? modifiedBy, CancellationToken ct) => throw new NotSupportedException();
    }
}
