using Konbini.Api.Features.Products.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Konbini.Api.Features.Common.Persistence.Configurations;

public class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        // 檢查約束是最後一道防線：程式寫錯也存不進負數的庫存。條件只能寫成 SQL 字串，EF 沒有對應的 LINQ。
        // 不加上限（stock <= 999）：取消訂單歸還的是實際收回的貨，可以超過後台調整的上限，加了取消就會失敗
        builder.ToTable("products", t => t.HasCheckConstraint("ck_products_stock", "stock >= 0"));
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Name).HasMaxLength(200).IsRequired();
        builder.Property(p => p.ImageUrl).HasMaxLength(500);
        builder.HasIndex(p => p.Type);
        builder.HasIndex(p => p.Status);

        // 具名的 query filter（EF Core 10）：後台只略過 Listed，看得到下架的商品，已軟刪除的仍然排除。
        // 沒有名字的話只能 IgnoreQueryFilters() 全部略過
        builder.HasQueryFilter(Product.SoftDeleteFilter, p => p.Status != EntityStatus.Deleted);
        builder.HasQueryFilter(Product.ListedFilter, p => p.IsListed);
    }
}
