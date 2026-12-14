using Konbini.Api.Features.Common.Abstractions;
using Konbini.Api.Features.Common.Persistence;
using Konbini.Api.Features.Products.Commands;
using Konbini.Api.Features.Products.Models;
using Konbini.Api.Features.Products.Repositories;
using Xunit;

namespace Konbini.Tests.Unit;

public class SetProductListingHandlerTests
{
    private const int ProductId = 1;

    [Theory]
    [InlineData(true, false)]   // 下架
    [InlineData(false, true)]   // 上架
    public async Task ChangesListing_AndSaves(bool current, bool target)
    {
        var product = new Product { Id = ProductId, IsListed = current };
        var uow = new FakeUnitOfWork();

        var result = await Handle(new SetProductListingCommand(ProductId, target), product, uow);

        Assert.True(result.IsSuccess);
        Assert.Equal(target, product.IsListed);
        Assert.Equal(1, uow.SaveCount);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AlreadyInTargetState_SucceedsWithoutSaving(bool listed)
    {
        // 重複送出結果相同；不存檔，最後異動時間才不會被沒有改變的操作更新
        var product = new Product { Id = ProductId, IsListed = listed };
        var uow = new FakeUnitOfWork();

        var result = await Handle(new SetProductListingCommand(ProductId, listed), product, uow);

        Assert.True(result.IsSuccess);
        Assert.Equal(0, uow.SaveCount);
    }

    [Fact]
    public async Task UnknownOrDeleted_ReturnsNotFound()
    {
        var uow = new FakeUnitOfWork();

        var result = await Handle(new SetProductListingCommand(ProductId, false), product: null, uow);

        Assert.Equal(ErrorType.NotFound, result.Error?.Type);
        Assert.Equal(0, uow.SaveCount);
    }

    private static Task<Result> Handle(SetProductListingCommand command, Product? product, FakeUnitOfWork uow) =>
        new SetProductListingHandler(new FakeProductRepository(product), uow).Handle(command, CancellationToken.None);

    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public int SaveCount { get; private set; }

        public Task SaveChangesAsync(CancellationToken ct)
        {
            SaveCount++;
            return Task.CompletedTask;
        }

        public Task<IUnitOfWorkTransaction> BeginTransactionAsync(CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class FakeProductRepository(Product? product) : IProductRepository
    {
        public Task<Product?> GetForUpdateAsync(int id, CancellationToken ct) =>
            Task.FromResult(product?.Id == id ? product : null);

        public Task<AdminProductDto?> GetAdminByIdAsync(int id, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> TryAdjustStockAsync(int id, int delta, int modifiedBy, CancellationToken ct) => throw new NotSupportedException();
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
