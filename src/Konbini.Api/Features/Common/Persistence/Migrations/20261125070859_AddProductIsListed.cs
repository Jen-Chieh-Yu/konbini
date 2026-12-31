using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Konbini.Api.Features.Common.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddProductIsListed : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 既有商品一律上架：導入前沒有下架，全部都在賣。新商品由 Product.IsListed 的預設值 true 給值。
            // 工具產生的是 false，手動改成 true
            migrationBuilder.AddColumn<bool>(
                name: "is_listed",
                table: "products",
                type: "boolean",
                nullable: false,
                defaultValue: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "is_listed",
                table: "products");
        }
    }
}
