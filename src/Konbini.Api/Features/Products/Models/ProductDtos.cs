namespace Konbini.Api.Features.Products.Models;

/// <param name="Stock">庫存件數，0 表示售完。前端用來顯示售完、剩餘件數與數量上限。</param>
public record ProductDto(int Id, int Type, string Name, int Price, string? ImageUrl, int Stock);

public record ProductDetailDto(ProductDto Product, List<ProductDto> RelevantProducts);

/// <summary>後台的商品一覽。下架的商品也列出。</summary>
/// <param name="Stock">庫存件數，0 表示售完。</param>
/// <param name="IsListed">是否上架；下架的商品前台查不到、不能下單。</param>
/// <param name="ModifiedAt">最後異動時間（UTC）：下單扣庫存、取消訂單歸還庫存、後台調整庫存與上下架都會更新。</param>
public record AdminProductDto(int Id, int Type, string Name, int Price, int Stock, bool IsListed, DateTime ModifiedAt);
