using System.Linq.Expressions;
using Konbini.Api.Features.Common.Abstractions;
using Konbini.Api.Features.Common.Persistence;
using Konbini.Api.Features.Products.Models;
using Microsoft.EntityFrameworkCore;

namespace Konbini.Api.Features.Products.Repositories;

/// <summary>下單計價與檢查庫存用的商品快照投影，不把 entity 外洩到其他 feature。</summary>
/// <param name="IsDiscontinued">停售：已下架或已軟刪除。下單時回 409「已停售」並列品名。</param>
public record ProductSnapshot(int Id, string Name, int Price, string? ImageUrl, int Stock, bool IsDiscontinued);

public interface IProductRepository : IRepository
{
    /// <param name="type">商品類別；0 = 全部</param>
    /// <param name="ids">只取這些 Id 的商品；空集合 = 不限。和 type 同時給時兩個條件都要符合。</param>
    Task<PagedResult<ProductDto>> GetListAsync(int type, IReadOnlyCollection<int> ids, PageRequest paging, CancellationToken ct);

    Task<ProductDto?> GetByIdAsync(int id, CancellationToken ct);

    /// <summary>同類別的其他商品（相關商品），最多 8 筆。</summary>
    Task<List<ProductDto>> GetRelatedAsync(int type, int excludeId, CancellationToken ct);

    /// <summary>多關鍵字 OR 搜尋，任一命中即符合。</summary>
    Task<PagedResult<ProductDto>> SearchAsync(string[] keywords, PageRequest paging, CancellationToken ct);

    /// <summary>後台的商品一覽，依 Id 排序；下架的商品也列出，已軟刪除的不列出。</summary>
    Task<PagedResult<AdminProductDto>> GetAdminListAsync(PageRequest paging, CancellationToken ct);

    /// <summary>後台的單一商品（調整庫存後回傳最新的那一列）；下架的也查得到，已軟刪除的回 null。</summary>
    Task<AdminProductDto?> GetAdminByIdAsync(int id, CancellationToken ct);

    /// <summary>取出要修改的商品（追蹤中，改完由 IUnitOfWork 存檔）；下架的也查得到，已軟刪除的回 null。</summary>
    Task<Product?> GetForUpdateAsync(int id, CancellationToken ct);

    /// <summary>
    /// 依 Id 取商品快照（下單計價、檢查庫存用）。下架與已軟刪除的也回傳（<see cref="ProductSnapshot.IsDiscontinued"/>），
    /// 訊息才列得出品名；從來不存在的 Id 不在結果內。
    /// </summary>
    Task<Dictionary<int, ProductSnapshot>> GetSnapshotsAsync(IReadOnlyCollection<int> ids, CancellationToken ct);

    /// <summary>
    /// 庫存足夠時扣掉並回 true；不夠、商品不存在、已下架或已軟刪除時不改資料，回 false。
    /// 立即執行（ExecuteUpdate），不等 SaveChanges：要和訂單一起成立時，呼叫端先開 IUnitOfWork 的交易。
    /// </summary>
    /// <param name="modifiedBy">異動者的使用者 Id；ExecuteUpdate 不經過 AuditInterceptor，要自己傳。</param>
    Task<bool> TryDeductStockAsync(int id, int quantity, int? modifiedBy, CancellationToken ct);

    /// <summary>
    /// 把件數加回庫存（取消訂單）。已下架、已軟刪除的商品也加回去：庫存是實際收回的貨，商品之後恢復上架時件數才正確。
    /// 不受 <see cref="Product.MaxStock"/> 限制。
    /// 立即執行（ExecuteUpdate）：要和訂單狀態一起成立時，呼叫端先開 IUnitOfWork 的交易。
    /// </summary>
    /// <param name="modifiedBy">異動者的使用者 Id；ExecuteUpdate 不經過 AuditInterceptor，要自己傳。</param>
    Task RestockAsync(int id, int quantity, int? modifiedBy, CancellationToken ct);

    /// <summary>
    /// 後台調整庫存：調整後的件數在 0 到 <see cref="Product.MaxStock"/> 之間時增減並回 true；
    /// 超出範圍、商品不存在或已軟刪除時不改資料，回 false。下架的商品也能調整。立即執行（ExecuteUpdate）。
    /// </summary>
    /// <param name="modifiedBy">異動者的使用者 Id；ExecuteUpdate 不經過 AuditInterceptor，要自己傳。</param>
    Task<bool> TryAdjustStockAsync(int id, int delta, int modifiedBy, CancellationToken ct);
}

public sealed class ProductRepository(AppDbContext db) : IProductRepository
{
    private const int RelatedLimit = 8;

    private static readonly Expression<Func<Product, ProductDto>> ToDto =
        p => new ProductDto(p.Id, p.Type, p.Name, p.Price, p.ImageUrl, p.Stock);

    private static readonly Expression<Func<Product, AdminProductDto>> ToAdminDto =
        p => new AdminProductDto(p.Id, p.Type, p.Name, p.Price, p.Stock, p.IsListed, p.ModifiedOn);

    /// <summary>後台用：略過「只留上架中」，已軟刪除的仍然排除。</summary>
    private IQueryable<Product> IncludingUnlisted => db.Products.IgnoreQueryFilters([Product.ListedFilter]);

    public async Task<PagedResult<ProductDto>> GetListAsync(
        int type, IReadOnlyCollection<int> ids, PageRequest paging, CancellationToken ct)
    {
        var query = db.Products.AsNoTracking().Where(p => type == 0 || p.Type == type);
        // 沒給 Id 時不加條件，SQL 裡才不會多出一段永遠成立的 ANY(@ids)；
        // 下架與軟刪除的商品由 query filter 排除，和查不到的 Id 一樣不在結果內（購物車校正標成「已下架」）
        if (ids.Count > 0)
        {
            query = query.Where(p => ids.Contains(p.Id));
        }

        return await query
            .OrderBy(p => p.Id)
            .Select(ToDto)
            .ToPagedResultAsync(paging, ct);
    }

    public async Task<ProductDto?> GetByIdAsync(int id, CancellationToken ct)
        => await db.Products.AsNoTracking()
            .Where(p => p.Id == id)
            .Select(ToDto)
            .FirstOrDefaultAsync(ct);

    public async Task<PagedResult<AdminProductDto>> GetAdminListAsync(PageRequest paging, CancellationToken ct)
        => await IncludingUnlisted.AsNoTracking()
            .OrderBy(p => p.Id)
            .Select(ToAdminDto)
            .ToPagedResultAsync(paging, ct);

    public async Task<AdminProductDto?> GetAdminByIdAsync(int id, CancellationToken ct)
        => await IncludingUnlisted.AsNoTracking()
            .Where(p => p.Id == id)
            .Select(ToAdminDto)
            .FirstOrDefaultAsync(ct);

    public async Task<Product?> GetForUpdateAsync(int id, CancellationToken ct)
        => await IncludingUnlisted.FirstOrDefaultAsync(p => p.Id == id, ct);

    public async Task<List<ProductDto>> GetRelatedAsync(int type, int excludeId, CancellationToken ct)
        => await db.Products.AsNoTracking()
            .Where(p => p.Type == type && p.Id != excludeId)
            // PostgreSQL 不保證未排序查詢的順序（MySQL InnoDB 依主鍵叢集，過去「剛好」有序）
            .OrderBy(p => p.Id)
            .Take(RelatedLimit)
            .Select(ToDto)
            .ToListAsync(ct);

    public async Task<PagedResult<ProductDto>> SearchAsync(string[] keywords, PageRequest paging, CancellationToken ct)
    {
        if (keywords.Length == 0)
        {
            return new([], paging.Page, paging.PageSize, 0);
        }

        // 多關鍵字 OR：所有樣式放進同一個陣列參數，轉成 EXISTS (… unnest(@patterns) … ILIKE …)。
        // 運算式樹深度與關鍵字數量無關；原本每個關鍵字 Union 一次，深度隨數量增加，1000 個就 stack overflow
        // ILike 不分大小寫（PostgreSQL 的 LIKE／Contains 會區分）；% 與 _ 先跳脫，避免使用者輸入被當成萬用字元
        var patterns = keywords.Select(k => $"%{EscapeLike(k)}%").ToArray();

        return await db.Products.AsNoTracking()
            .Where(p => patterns.Any(pattern => EF.Functions.ILike(p.Name, pattern, LikeEscape)))
            .OrderBy(p => p.Id)
            .Select(ToDto)
            .ToPagedResultAsync(paging, ct);
    }

    private const string LikeEscape = "\\";

    private static string EscapeLike(string value)
        => value.Replace(LikeEscape, LikeEscape + LikeEscape)
            .Replace("%", LikeEscape + "%")
            .Replace("_", LikeEscape + "_");

    // 兩個 filter 都略過：停售（下架、軟刪除）的商品也要讀得到品名，由呼叫端依 IsDiscontinued 回 409
    public async Task<Dictionary<int, ProductSnapshot>> GetSnapshotsAsync(IReadOnlyCollection<int> ids, CancellationToken ct)
        => await db.Products.IgnoreQueryFilters().AsNoTracking()
            .Where(p => ids.Contains(p.Id))
            .Select(p => new ProductSnapshot(
                p.Id, p.Name, p.Price, p.ImageUrl, p.Stock, !p.IsListed || p.Status == EntityStatus.Deleted))
            .ToDictionaryAsync(p => p.Id, ct);

    // 條件式 UPDATE：「夠不夠」和「扣掉」在同一個陳述式裡由資料庫判斷（UPDATE … WHERE stock >= @quantity），
    // 兩筆訂單同時扣同一項商品也不會超賣。query filter 對 ExecuteUpdate 一樣生效，下架與軟刪除的商品扣不到
    public async Task<bool> TryDeductStockAsync(int id, int quantity, int? modifiedBy, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var affected = await db.Products
            .Where(p => p.Id == id && p.Stock >= quantity)
            .ExecuteUpdateAsync(s => s
                .SetProperty(p => p.Stock, p => p.Stock - quantity)
                .SetProperty(p => p.ModifiedOn, now)
                .SetProperty(p => p.ModifiedBy, modifiedBy), ct);
        return affected == 1;
    }

    public async Task RestockAsync(int id, int quantity, int? modifiedBy, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        await db.Products.IgnoreQueryFilters()
            .Where(p => p.Id == id)
            .ExecuteUpdateAsync(s => s
                .SetProperty(p => p.Stock, p => p.Stock + quantity)
                .SetProperty(p => p.ModifiedOn, now)
                .SetProperty(p => p.ModifiedBy, modifiedBy), ct);
    }

    // 用增減量，不用「設定成 N 件」：讀出 10 件要設成 8 件時，中間被買走的那件會被蓋掉。
    // 範圍檢查寫在 WHERE，和同時間的下單由資料庫排隊判斷，調整後不會小於 0 或超過上限
    public async Task<bool> TryAdjustStockAsync(int id, int delta, int modifiedBy, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var affected = await IncludingUnlisted
            .Where(p => p.Id == id && p.Stock + delta >= 0 && p.Stock + delta <= Product.MaxStock)
            .ExecuteUpdateAsync(s => s
                .SetProperty(p => p.Stock, p => p.Stock + delta)
                .SetProperty(p => p.ModifiedOn, now)
                .SetProperty(p => p.ModifiedBy, modifiedBy), ct);
        return affected == 1;
    }
}
