using Konbini.Api.Features.Common.Abstractions;
using Konbini.Api.Features.Common.Persistence;
using Konbini.Api.Features.Products.Errors;
using Konbini.Api.Features.Products.Repositories;

namespace Konbini.Api.Features.Products.Commands;

/// <param name="IsListed">true = 上架、false = 下架。</param>
public record SetProductListingCommand(int Id, bool IsListed);

/// <summary>
/// 後台上架、下架商品。只有管理員能呼叫（Admin policy 掛在 route group）。
/// 已經是目標狀態時不改資料、照樣成功（PUT／DELETE 重複送出結果相同）。
/// 一般的 SaveChanges 就夠：同時上架與下架時以後送到的為準，不會像庫存一樣算錯數字；
/// modified_on、modified_by 由 AuditInterceptor 填入。
/// </summary>
public class SetProductListingHandler(IProductRepository products, IUnitOfWork unitOfWork)
    : ICommandHandler<SetProductListingCommand, Result>
{
    public async Task<Result> Handle(SetProductListingCommand command, CancellationToken ct)
    {
        var product = await products.GetForUpdateAsync(command.Id, ct);
        if (product is null)
        {
            return ProductErrors.NotFound;
        }

        if (product.IsListed != command.IsListed)
        {
            product.IsListed = command.IsListed;
            await unitOfWork.SaveChangesAsync(ct);
        }

        return Result.Success();
    }
}
