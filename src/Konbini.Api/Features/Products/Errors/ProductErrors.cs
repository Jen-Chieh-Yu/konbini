using Konbini.Api.Features.Common.Abstractions;
using Konbini.Api.Features.Products.Models;

namespace Konbini.Api.Features.Products.Errors;

/// <summary>Products 的業務錯誤。</summary>
public static class ProductErrors
{
    public static readonly Error NotFound = Error.NotFound("找不到商品");

    /// <summary>
    /// 調整後的庫存超出範圍：要看目前的件數才知道，是和資料狀態的衝突，回 409（調整數量本身的格式錯誤回 400）。
    /// key 用 delta，畫面才能標在輸入框上；件數是檢查當下的值，之後可能又被買走。
    /// </summary>
    public static Error StockOutOfRange(int currentStock) =>
        Error.Conflict("delta", $"調整後的庫存須在 0 到 {Product.MaxStock} 件之間（目前 {currentStock} 件）");
}
