using Konbini.Api.Features.Common.Persistence;

namespace Konbini.Api.Features.Products.Models;

public class Product : AuditableEntity
{
    /// <summary>後台調整庫存的上限：調整後的件數要在 0 到這個數字之間，一次增減也不超過這個數字。取消訂單歸還庫存不受限。</summary>
    public const int MaxStock = 999;

    /// <summary>query filter 的名稱：軟刪除（所有查詢都排除）。</summary>
    public const string SoftDeleteFilter = "SoftDelete";

    /// <summary>
    /// query filter 的名稱：只留上架中的商品。前台照常套用；後台用 <c>IgnoreQueryFilters([ListedFilter])</c> 只略過這一個，
    /// 已軟刪除的商品仍然排除。
    /// </summary>
    public const string ListedFilter = "Listed";

    public int Id { get; set; }

    /// <summary>商品類別：0 保留給「全部」查詢；1 零食、2 泡麵、3 飲品。</summary>
    public int Type { get; set; }

    public string Name { get; set; } = string.Empty;
    public int Price { get; set; }
    public string? ImageUrl { get; set; }

    /// <summary>
    /// 庫存件數，0 表示售完；不會小於 0（資料庫的 ck_products_stock 也會擋）。
    /// 下單時用條件式 UPDATE 扣（ProductRepository.TryDeductStockAsync），不要讀出來在 C# 裡減完再存回去：
    /// 兩筆訂單同時讀到同一個數字就會超賣。後台調整同理（TryAdjustStockAsync）。
    /// </summary>
    public int Stock { get; set; }

    /// <summary>
    /// 是否上架。下架的商品前台查不到、不能下單，後台照常列出、可以調整庫存。
    /// 和軟刪除（Status）分開：下架是暫時不賣、隨時可以重新上架；軟刪除是當作不存在。
    /// </summary>
    public bool IsListed { get; set; } = true;
}
