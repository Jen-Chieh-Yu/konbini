using Konbini.Api.Features.Common.Abstractions;
using Konbini.Api.Features.Products.Errors;
using Konbini.Api.Features.Products.Models;
using Konbini.Api.Features.Products.Repositories;

namespace Konbini.Api.Features.Products.Commands;

/// <param name="Delta">增減的件數：補貨為正、盤點報廢為負。</param>
public record AdjustStockRequest(int Delta);

/// <summary>AdminId 取自 token，記成這次異動的 modified_by。</summary>
public record AdjustStockCommand(int Id, int AdminId, int Delta);

/// <summary>
/// 後台調整庫存。只有管理員能呼叫（Admin policy 掛在 route group）。
/// 用條件式 UPDATE 增減，和同時間的下單不會互相蓋掉；成功時回傳調整後的那一列。
/// </summary>
public class AdjustStockHandler(IProductRepository products)
    : ICommandHandler<AdjustStockCommand, Result<AdminProductDto>>
{
    public async Task<Result<AdminProductDto>> Handle(AdjustStockCommand command, CancellationToken ct)
    {
        // 不用 Math.Abs：int.MinValue 取絕對值會溢位
        if (command.Delta == 0)
        {
            return Error.Validation("delta", "調整數量不可為 0");
        }
        if (command.Delta < -Product.MaxStock || command.Delta > Product.MaxStock)
        {
            return Error.Validation("delta", $"調整數量須在 -{Product.MaxStock} 到 {Product.MaxStock} 之間");
        }

        if (!await products.TryAdjustStockAsync(command.Id, command.Delta, command.AdminId, ct))
        {
            // 改不到：商品不存在，或調整後超出範圍。重新讀一次，訊息才是現在的件數
            var current = await products.GetAdminByIdAsync(command.Id, ct);
            return current is null
                ? ProductErrors.NotFound
                : ProductErrors.StockOutOfRange(current.Stock);
        }

        // ExecuteUpdate 不回傳資料，重新讀出調整後的那一列；這段時間被刪除的話回 404
        var updated = await products.GetAdminByIdAsync(command.Id, ct);
        return updated is null ? ProductErrors.NotFound : updated;
    }
}
