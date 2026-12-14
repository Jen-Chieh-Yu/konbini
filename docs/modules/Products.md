# Products 商品

> 記錄現有程式的實際行為。改規則時，程式與本文件放在同一支 Pull Request 更新。
> 跨模組的流程見 [模組總覽](README.md)。

## 用例

| 用例 | 誰 | API | 畫面 |
|---|---|---|---|
| 首頁看各分類的商品 | 訪客、會員 | `GET /api/products?type=&page=1&pageSize=12` | `views/HomeView.vue`（`/`） |
| 瀏覽商品列表、切換分類 | 訪客、會員 | `GET /api/products?type=&page=&pageSize=` | `ProductsView.vue`（`/products?type=&page=`） |
| 看商品明細與相關商品 | 訪客、會員 | `GET /api/products/{id}` | `ProductDetailView.vue`（`/products/:id`） |
| 加入購物車 | 訪客、會員 | 沒有（見 [Cart](Cart.md)） | 列表、明細頁的「加入購物車」 |
| 依 Id 取商品（購物車校正） | 訪客、會員 | `GET /api/products?ids=1&ids=2&pageSize=100` | 購物車頁、結帳頁（見 [Cart「校正」](Cart.md#校正)） |
| 看商品與庫存一覽 | 管理員 | `GET /api/admin/products?page=&pageSize=` 🛠️ | `AdminProductsView.vue`（`/admin/products?page=`） |
| 調整庫存（補貨、盤點） | 管理員 | `POST /api/admin/products/{id}/stock-adjustments` 🛠️ | 後台一覽的「調整庫存」（`StockAdjustDialog.vue`） |
| 上架、下架 | 管理員 | `PUT`／`DELETE /api/admin/products/{id}/listing` 🛠️ | 後台一覽的「上架」「下架」 |

🛠️ = 只有管理員，不是管理員時回 403（見 [Auth「角色與管理員」](Auth.md#角色與管理員)）。

後端：[ProductEndpoints.cs](../../src/Konbini.Api/Features/Products/Endpoints/ProductEndpoints.cs)、
[ProductRepository.cs](../../src/Konbini.Api/Features/Products/Repositories/ProductRepository.cs)。
前端：[features/Products/](../../src/Konbini.Client/src/features/Products/)、
[views/HomeView.vue](../../src/Konbini.Client/src/views/HomeView.vue)。

## 業務規則

### 分類

| `type` | 名稱（前端 `CATEGORIES`） |
|---|---|
| 0 | 全部商品（只用於查詢，商品本身不會是 0） |
| 1 | 零食 |
| 2 | 泡麵 |
| 3 | 飲品 |

- 定義在後端 `Product.Type` 的註解，名稱在前端 [shared/constants/catalog.ts](../../src/Konbini.Client/src/shared/constants/catalog.ts)。
- 不帶 `type` 視為 0。不在上表的值（例：5）不會報錯，回傳空列表。

### 列表

- 依商品 Id 由小到大排序，分頁規則見 [模組總覽「共同規則」](README.md#2-模組關係)。
- 已下架、已軟刪除的商品不列出（見下方「上下架」）。
- `ids`：重複帶（`ids=1&ids=2`）時只回這些 Id 的商品，和 `type` 同時給時兩個條件都要符合；不帶就不限。
  查不到的 Id（不存在、已下架、已軟刪除）不在結果內，不回錯誤。數量不另設上限，一頁最多 100 筆，前端校正時帶 `pageSize=100`。
  值不是整數時回 400。
- 每筆回傳 `id`、`type`、`name`、`price`、`imageUrl`、`stock`；價格是新台幣整數。

### 明細與相關商品

- 查無商品（含已下架、已軟刪除）回 404 ProblemDetails，`general`：找不到商品。
- 相關商品：同分類、排除自己，依 Id 由小到大取前 8 筆（`ProductRepository.RelatedLimit`），不分頁；已下架的不列出。

### 庫存

- `stock` 是庫存件數，0 表示售完；資料庫有檢查約束，不會小於 0。列表、明細、相關商品、搜尋都回傳精確的件數。
- 售完的商品照常列出，不隱藏，排序也不變。
- 下單時扣庫存、取消訂單時歸還（見 [Orders「庫存」](Orders.md#庫存)）；管理員可以從後台調整（見下方「調整庫存」）。
- 新資料庫由種子資料的 `Stock` 欄給值；導入庫存（2026-11-18）之前就存在的商品一律是 100 件。
- 決策與理由見 [DD-ORD-002](decisions/Orders.md#dd-ord-002庫存與扣庫存2026-11-18使用者決定claudemd-6庫存欄位與扣庫存交易)。

### 後台的商品一覽

- 列出所有未軟刪除的商品（含已下架），依 Id 由小到大排序，分頁規則同前台列表；沒有分類篩選。
- 每筆回傳 `id`、`type`、`name`、`price`、`stock`、`isListed`、`modifiedAt`。`modifiedAt` 是最後異動時間（UTC），
  下單扣庫存、取消訂單歸還庫存、調整庫存、上下架都會更新。

### 調整庫存

- 送增減量 `{ "delta": N }`：補貨為正、盤點報廢為負。不提供「設定成 N 件」：讀出到送出之間被買走的件數會被蓋掉。
- 檢查順序與訊息（`errors` 的 key 都是 `delta`）：

| 情況 | 狀態碼 | 訊息 |
|---|---|---|
| `delta` 是 0（含沒有帶） | 400 | 調整數量不可為 0 |
| `delta` 小於 -999 或大於 999 | 400 | 調整數量須在 -999 到 999 之間 |
| `delta` 不是整數、body 不是 JSON | 400 | ProblemDetails 的 `title`：請求格式錯誤。（沒有 `errors`） |
| 商品不存在或已軟刪除 | 404 | `general`：找不到商品 |
| 調整後小於 0 或大於 999 | 409 | 調整後的庫存須在 0 到 999 件之間（目前 N 件） |
| 成功 | 200 | 調整後的那一列（同後台一覽的欄位） |

- 範圍由資料庫的條件式更新判斷（`WHERE stock + delta BETWEEN 0 AND 999`），和同時間的下單不會互相蓋掉，也不會變成負數。
  409 的件數是重新讀出的值。
- 已下架的商品也能調整（補貨後再上架）。
- 上限 999 只管後台的調整；取消訂單歸還庫存不受限，可能超過 999，這時後台只能往下減。
- 不另外記錄每一次的異動，只更新 `modified_on`、`modified_by`（下一筆訂單會蓋掉）。

### 上下架

- `PUT …/listing` 上架、`DELETE …/listing` 下架，成功回 204；已經是目標狀態時照樣回 204，不更新最後異動時間。
  商品不存在或已軟刪除回 404 `general`：找不到商品。
- 下架的商品：前台的列表、分類、首頁、明細（404）、相關商品、搜尋、購物車校正（標成「已下架」）都看不到；
  下單時回 409「下列商品已停售：{品名}」（見 [Orders「庫存」](Orders.md#庫存)）。後台照常列出，可以調整庫存、重新上架。
- 下架不影響已成立的訂單：訂單明細存的是下單當時的快照；取消這種訂單照樣歸還庫存。
- 和軟刪除分開（`is_listed`）；有了下架之後不提供刪除商品。
- 決策與理由見 [DD-PRD-001](decisions/Products.md#dd-prd-001後台調整庫存與上下架2026-11-25使用者決定claudemd-6後台補庫存與上下架)。

### 商品資料的來源

- 沒有新增、修改（品名、價格）、刪除商品的 API；後台只能調整庫存與上下架。
- API 啟動時，資料庫完全沒有商品（含已軟刪除的）才從
  [products.csv](../../src/Konbini.Api/Features/Common/Persistence/Seed/products.csv) 匯入種子資料（`DataSeeder`）。

## 前端行為

- **首頁**：零食、泡麵、飲品各取第 1 頁 12 筆（`PREVIEW_COUNT`），並顯示各分類的總數；
  「看全部{分類名稱}」連到 `/products?type=`；某分類沒有商品時顯示「目前沒有{分類名稱}商品」。主視覺與特集區塊是固定文案，沒有後端資料。
  首頁有載入中（骨架屏）與錯誤狀態（「暫時看不到商品」＋「重新載入」）。
- **商品列表**：分類與頁碼放在網址（`?type=`、`?page=`），切換分類時回到第 1 頁。
  載入中顯示「載入中…」；載入失敗沒有錯誤提示。
- **商品明細**：
  - 價格下方：售完顯示「已售完」；剩 1–5 件顯示「僅剩 N 件」；超過 5 件不顯示數字。
  - 數量輸入框預設 1，上限是庫存與 99 取小的；清空時回到 1。售完時輸入框與「加入購物車」停用。
  - 按「加入購物車」後依 [Cart](Cart.md) 的規則加入，並提示結果。
  - 載入中顯示轉圈；查無商品（含網址的 Id 不是正整數）顯示「找不到這項商品」與「逛逛其他商品」「回首頁」；
    載入失敗顯示「暫時看不到這項商品」與「重新載入」。
- 列表頁的「加入購物車」一次加 1 件，並提示結果（見 [Cart](Cart.md)）；售完的商品按鈕顯示「已售完」並停用。
- **後台的商品與庫存（`/admin/products`）**：表格欄位是 ID、分類、品名、價格、庫存、最後異動（台灣時間）。
  庫存 0 標「已售完」，1–5 件標「庫存偏低」（和明細頁「僅剩 N 件」同一個門檻 `LOW_STOCK_THRESHOLD`）。
  頁碼放在網址（`?page=`）。1200px 以下改成卡片列表（左側選單占 200px，加上操作欄的表格約 890px，放不下），操作按鈕放在卡片下方。
  有載入中、錯誤（「暫時看不到商品」＋「重新載入」）、沒有商品、沒有權限（403）四種狀態。
  - 品名旁標「已下架」（白底灰字，不用 el-tag 的 info 灰：對比不到 4.5:1）。
  - 每一列有「調整庫存」與「下架」（已下架的是「上架」）。
  - 「調整庫存」開對話框：顯示品名、提示「補貨輸入正數，盤點報廢輸入負數。……」，輸入增減件數，下方即時顯示「目前 N 件 → 調整後 M 件」。
    輸入框的範圍限制在調整後 0–999；數量是 0 時「確認調整」停用。成功時關閉對話框、提示「「{品名}」的庫存已調整為 N 件」，那一列換成最新的值；
    失敗時在輸入框下方顯示後端的訊息，對話框不關，列表在背景重新載入（件數可能已經變了），增減件數歸零。
  - 「下架」先確認：「確定要下架「{品名}」嗎？前台會看不到這項商品，購物車裡有這項商品的顧客也要先移除才能結帳。」，
    按鈕是「下架」「保留上架」。「上架」不確認。成功時提示「已下架「{品名}」」／「已上架「{品名}」」，並重新載入列表。

## 尚未實作

- 首頁的商品卡片不顯示售完。
- 列表與明細頁的四種畫面狀態、Element Plus 元件、`formatMoney`：見 CLAUDE.md §6「前端 feature 頁面遷移到 UI 規範」。
- 商品的新增、改價、改名、刪除；庫存異動紀錄（見 [DD-PRD-001](decisions/Products.md#dd-prd-001後台調整庫存與上下架2026-11-25使用者決定claudemd-6後台補庫存與上下架)「未做」）。
