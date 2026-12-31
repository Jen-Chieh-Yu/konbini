# Konbini 資料庫規範

## 基本設定

- 資料庫：PostgreSQL 18（Npgsql provider）
- 編碼：UTF8（官方映像預設），中文與 emoji 都存得下
- 時區：資料庫一律存 UTC（`timestamptz`），顯示時才轉 Asia/Taipei
- 比對區分大小寫：不分大小寫的比對要明確處理——Email 寫入前正規化成小寫，
  搜尋用 `EF.Functions.ILike`（不要用 `Contains`，它在 PostgreSQL 會區分大小寫）

## 命名

- 資料表：小寫底線，複數。products、order_items
- 欄位：小寫底線。unit_price、contact_name
- 主鍵：id（代碼表用自然鍵：cities.city_code、districts.district_code）
- 外鍵：<單數表名>\_id。product_id、order_id
- 索引：`ix_<表名>_<欄位>`，唯一索引也一樣（EF Core 預設命名，例：`ix_users_email`），不另外 HasDatabaseName
- 檢查約束：`ck_<表名>_<欄位>`（例：`ck_products_stock`），由 `HasCheckConstraint` 指定名稱

由 `EFCore.NamingConventions` 的 `UseSnakeCaseNamingConvention()` 自動轉換，
C# 照常用 PascalCase（UnitPrice → unit_price），不要在 Configuration 逐一 HasColumnName。
PostgreSQL 會把未加引號的識別字轉成小寫，統一小寫底線，手寫 SQL 時就不必加雙引號。

## 欄位說明

- 每個資料表與欄位都用 `HasComment()` 寫中文說明，格式是「中文名稱」或「中文名稱（補充說明）」。
  資料表寫成「中文名稱（一句話說明用途）」，寫在 `ToTable("users", t => t.HasComment("會員（註冊的帳號；Email 驗證完成才能登入）"))`；
  共用欄位統一寫在 `AppDbContext`，各 Configuration 不重複寫。
- 說明會寫進資料庫（`COMMENT ON`），也是[資料表文件](database/README.md)的中文名稱與說明來源；缺少說明時測試會失敗。
- 說明是 schema 的一部分：改說明文字也要產生 Migration。

## 欄位型別

| 用途                   | 型別（C# → PostgreSQL）                         |
| ---------------------- | ----------------------------------------------- |
| 金額、單價、小計       | int → integer（新台幣整數）                     |
| 重量、數量（可能小數） | decimal → numeric(18,3)（以 `HasPrecision(18,3)` 指定，未指定時是不限精度的 numeric） |
| 件數                   | int → integer                                   |
| 時間                   | DateTime（Kind=Utc）→ timestamptz               |
| 日期（不含時間）       | DateOnly → date                                 |
| 布林                   | bool → boolean                                  |
| 狀態列舉               | enum → integer（依底層型別，預設 int；要 smallint 須宣告 `enum X : short`） |
| 文字                   | string → varchar(n)，長度以 HasMaxLength 指定   |

`timestamptz` 只接受 UTC：寫入的 DateTime 必須是 `DateTime.UtcNow` 這類 Kind=Utc 的值，
Kind=Local／Unspecified 會在寫入時丟例外（Npgsql 的刻意設計，避免時區被悄悄換算）。

金額絕不使用浮點數（real／double precision）。本專案金額一律為新台幣整數，
統一用 integer（C# 端為 int），不使用 numeric——
沒有小數需求，整數讓計算與比較最單純。

## 共用欄位

所有業務資料表包含：

- id
- created_on（timestamptz，UTC）
- created_by（建立者 user id；null 表示沒有登入身分，例：註冊、種子資料）
- modified_on（timestamptz，UTC）
- modified_by（最後異動者 user id；null 同上）
- status（smallint，對應 C# enum）

C# 屬性名為 CreatedOn / CreatedBy / ModifiedOn / ModifiedBy / Status，
資料庫欄位名依本文件命名規則轉為小寫底線。

繼承 `AuditableEntity`，由 `AuditInterceptor` 在寫入前填入，Handler 不用自己設定。
代碼表（cities、districts）不包含這些欄位。created_by、modified_by 沒有外鍵約束。

status 兼作軟刪除：enum 內含 Deleted 狀態，不另設 is_deleted 欄位；
一般查詢由 `HasQueryFilter` 預設過濾 Deleted，新的業務表要記得加。
刪除商品時將 status 標為 Deleted，
因為歷史訂單需要保留當時的商品資訊。

## 訂單快照

訂單明細必須保存下單當時的商品名稱與單價，不要只存 product_id
然後 join 回商品表——商品改價或改名後，歷史訂單金額會跑掉。

order_items 的快照欄位：product_name、unit_price、image_url（下單當時的值，不隨商品變動）；
另有 product_id、quantity、subtotal。

## 索引

- 所有外鍵欄位建索引。
- 常用查詢條件建索引：orders.user_id、orders.created_on、
  products.type、products.status
- 商品搜尋目前用 `ILIKE '%關鍵字%'`（無法使用一般索引）；量大時改用
  `pg_trgm` 的 GIN 索引或全文檢索，不要硬撐。

> 現況：只有 order_items.order_id、email_verification_tokens.user_id 與 password_reset_tokens.user_id 設了外鍵約束；orders.user_id、orders.city_code／district_code、
> order_items.product_id、districts.city_code 是邏輯關聯（沒有 FK 約束），其中有索引的是
> orders.user_id 與 districts.city_code。
> 關聯圖見[資料表文件](database/README.md)；只存 Id 的欄位要列進 `LooseReferenceTests` 的允許清單並寫下原因。

## 庫存

- products.stock（integer NOT NULL）：庫存件數，0 表示售完。檢查約束 `ck_products_stock`（`stock >= 0`），
  程式寫錯時資料庫也存不進負數。
- 加欄位的 Migration 把既有商品填成 100；新資料庫由種子資料（`products.csv` 的 `Stock` 欄）給值。
- 扣庫存的寫法見下方「交易」；規則與理由見 docs/modules/decisions/Orders.md DD-ORD-002。
- 後台調整庫存同樣用條件式更新（`WHERE stock + @delta BETWEEN 0 AND 999`），上限 999 只寫在程式（`Product.MaxStock`）：
  取消訂單歸還的是實際收回的貨，可以超過 999，所以不加上限的檢查約束。

## 上下架

- products.is_listed（boolean NOT NULL）：是否上架。加欄位的 Migration 把既有商品填成 true；工具產生的預設值是 false，要手動改。
- 和共用欄位的 status（軟刪除）分開：下架是暫時不賣、後台看得到、隨時能重新上架；軟刪除是當作不存在。
  用 status 兼下架的話，後台每個查詢都得 `IgnoreQueryFilters()`，連真正刪除的也一起撈出來。
- products 的兩個 query filter 都具名（EF Core 10）：`Product.SoftDeleteFilter`（status）與 `Product.ListedFilter`（is_listed）。
  前台的查詢、扣庫存照常套用兩個；後台用 `IgnoreQueryFilters([Product.ListedFilter])` 只略過上架的那一個；
  下單讀商品快照時兩個都略過，才讀得到停售商品的品名。
- 規則與理由見 docs/modules/decisions/Products.md DD-PRD-001。

## 訂單狀態

- orders.order_status（smallint NOT NULL）：訂單狀態，C# 是 `OrderStatus : short`（1 = 處理中、9 = 已取消）。數值留間隔，之後的已出貨、已完成插在中間，不必改既有資料。和共用欄位的 status（稽核與軟刪除）是兩件事。
- orders.cancelled_on（timestamptz，可為 null）：取消的時間；modified_on 之後有其他異動會被覆蓋，所以另外記錄。
- 加欄位的 Migration 把既有訂單填成 1（處理中）；工具產生的預設值是 0，要手動改。
- 不加檢查約束：值只由程式寫入，不會被算術更新（和 `ck_products_stock` 的情況不同）。
- 規則與理由見 docs/modules/decisions/Orders.md DD-ORD-003。

## 角色

- users.role（smallint NOT NULL）：角色，C# 是 `UserRole : short`（1 = 顧客、2 = 管理員）。角色沒有先後順序，數值不留間隔。
- 加欄位的 Migration 把既有帳號填成 1（顧客）；工具產生的預設值是 0，要手動改。
- 管理員只能由 API 啟動時的 `Admin:Email` 設定產生（DataSeeder），沒有改角色的 API。
- 規則與理由見 docs/modules/decisions/Auth.md DD-AUT-004。

## Email 驗證

- users.email_verified_on（timestamptz，可為 null）：完成 Email 驗證的時間，null 表示還沒驗證、不能登入。
  加欄位的 Migration 把既有帳號填成套用當時的時間（視為已驗證）。
- email_verification_tokens：驗證信中的 token，只存 SHA-256 雜湊值（token_hash，char(64)，唯一索引），不存原文。
  expires_on 是效期，used_on 是完成驗證的時間；用過的 token 保留，被新的驗證信取代的 token 直接刪除（不是軟刪除）。
  使用者軟刪除後，HasQueryFilter 也查不到他的 token。
- 規則與理由見 docs/modules/decisions/Auth.md DD-AUT-001。

## 重設密碼

- password_reset_tokens：重設密碼信中的 token，欄位與 email_verification_tokens 相同（token_hash 只存 SHA-256 雜湊值、
  char(64)、唯一索引；expires_on、used_on）。效期 30 分鐘；用過的 token 保留（再點一次回「已使用過」），
  被新的重設信取代、或重設成功時同一帳號其他未使用的 token，直接刪除（不是軟刪除）。
- 不和 email_verification_tokens 合併成一張表：兩種 token 用過之後的處理不同，合併的話要搬已上線的驗證資料。
- 規則與理由見 docs/modules/decisions/Auth.md DD-AUT-002。

## Migration

- 所有 schema 變更走 EF Core Migration，不手寫 DDL、不直接改資料庫。
- API 啟動時自動套用（`MigrateAsync`）；指令見 README「修改資料表結構」。
- Migration 命名描述意圖：AddProductWeightUnit，不要 Update1。
- 產生 Migration 後先讀產出的檔案再套用，特別注意有沒有
  意外的 DROP COLUMN。
- 需要填資料的變更（例如新增 NOT NULL 欄位），
  拆成「新增可為空 → 補資料 → 改為 NOT NULL」三步。

## 查詢注意事項

- 列表查詢一律分頁，不使用無條件 ToList()（見 `docs/api-conventions.md`「分頁」）。
- 只取需要的欄位，用 Select 投影成 DTO，不要整個 Entity 撈出來。
- 唯讀查詢加 AsNoTracking()。
- 注意會 fallback 成 client-side evaluation 的寫法
  （例如在 Where 裡呼叫 C# 方法），那會把整張表撈進記憶體。
- 迴圈裡查詢是 N+1，改用 Include 或一次撈完再組。
- 查詢與更新一律用 EF 語法撰寫（LINQ、`ExecuteUpdateAsync`／`ExecuteDeleteAsync`），不用 `FromSql`、`ExecuteSql` 手寫 SQL。
  EF 沒有對應寫法的只有檢查約束的條件（`HasCheckConstraint` 的字串）。（2026-11-18 使用者決定）

## 交易

- 只呼叫 `SaveChangesAsync` 的用例不必開交易：一次 SaveChanges 本身就是一個交易。
- 立即執行的寫入（`ExecuteUpdateAsync`／`ExecuteDeleteAsync`）要和 SaveChanges 一起成立時，用 `IUnitOfWork.BeginTransactionAsync`
  開交易，最後 `CommitAsync`；沒有 Commit 就離開範圍（`await using`）時回滾。
- 下單（扣庫存、建訂單、建明細）在同一個交易內，任何一項庫存扣不到，整筆回滾。
- 扣庫存用條件式更新：`Where(p => p.Id == id && p.Stock >= 數量).ExecuteUpdateAsync(...)`，影響 0 筆就是庫存不足。
  不要讀出庫存在 C# 裡減完再存回去：兩筆訂單同時讀到同一個數字就會超賣。
- 一筆訂單扣多項商品時，依商品 Id 由小到大扣：兩筆訂單才不會各自鎖住一項、等待對方而死結。
- 取消訂單（改狀態、歸還庫存）在同一個交易內：先用條件式更新改狀態（`Where(o => … && o.OrderStatus == OrderStatus.Pending).ExecuteUpdateAsync(...)`），影響 0 筆就是已經取消，不歸還庫存；改到了才依商品 Id 由小到大 `stock = stock + 數量`。已軟刪除的商品也歸還（`IgnoreQueryFilters`）。
- `ExecuteUpdate`／`ExecuteDelete` 不經過 `AuditInterceptor`，`modified_on`、`modified_by` 要在同一個 `SetProperty` 裡自己設。
