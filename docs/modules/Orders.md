# Orders 訂單

> 記錄現有程式的實際行為。改規則時，程式與本文件放在同一支 Pull Request 更新。
> 跨模組的流程見 [模組總覽](README.md)。

## 用例

| 用例 | 誰 | API | 畫面 |
|---|---|---|---|
| 下單 | 已登入會員 | `POST /api/orders` 🔒 | `CheckoutView.vue`（`/checkout`） |
| 查看我的訂單 | 已登入會員 | `GET /api/orders?page=&pageSize=` 🔒 | `OrdersView.vue`（`/orders`） |
| 查看訂單明細 | 已登入會員 | `GET /api/orders/{id}` 🔒 | `OrderDetailView.vue`（`/orders/:id`） |
| 取消訂單 | 已登入會員 | `POST /api/orders/{id}/cancel` 🔒 | `OrderDetailView.vue`（`/orders/:id`） |

🔒 = 需要 JWT，沒有或失效時回 401。
後端：[OrderEndpoints.cs](../../src/Konbini.Api/Features/Orders/Endpoints/OrderEndpoints.cs)、
[CreateOrderCommand.cs](../../src/Konbini.Api/Features/Orders/Commands/CreateOrderCommand.cs)、
[CancelOrderCommand.cs](../../src/Konbini.Api/Features/Orders/Commands/CancelOrderCommand.cs)、
[OrderRepository.cs](../../src/Konbini.Api/Features/Orders/Repositories/OrderRepository.cs)。
前端：[features/Orders/](../../src/Konbini.Client/src/features/Orders/)。

## 流程：結帳

```mermaid
flowchart TD
  A["購物車按「前往結帳」"] ==> B{"已登入？"}
  B -.->|否| L(["導向 /login"])
  B ==>|是| C["結帳頁校正購物車<br>載入縣市清單"]
  C ==> F["填聯絡人、電話、縣市、行政區、地址、備註"]
  F ==> S["按「送出訂單」<br>POST /api/orders"]
  S ==>|201| OK(["清空購物車，提示「訂單已送出」<br>導向 /orders/{id}"])
  S -.->|400| E["按鈕上方列出錯誤訊息"]
  E -.-> F
  S -.->|"409（已停售、庫存不足）"| Q["列出停售的商品，或庫存不足的商品與剩餘件數<br>重新校正購物車，下方有「回購物車調整」"]
  Q -.->|回購物車調整| CART(["購物車 /cart"])
  S -->|401| X(["見 Auth：登入與 token 失效"])

  classDef step fill:#ccfbf1,stroke:#0f766e,color:#134e4a
  classDef done fill:#e5e7eb,stroke:#4b5563,color:#111827
  classDef stop fill:#fee2e2,stroke:#b91c1c,color:#7f1d1d
  classDef ask fill:#ffffff,stroke:#0f766e,color:#134e4a
  class A,C,F,S step
  class B ask
  class L,OK,CART done
  class E,Q,X stop

  linkStyle 0,2,3,4,5 stroke:#0f766e,stroke-width:2.5px
  linkStyle 1 stroke:#6b7280,stroke-width:1.5px
  linkStyle 6,7,8,9 stroke:#d97706,stroke-width:1.5px
  linkStyle 10 stroke:#b91c1c,stroke-width:1.5px
```

後端的檢查分三段：先檢查所有欄位、錯誤一次回傳（400）；欄位都通過後查商品是否存在（400）；最後檢查庫存（409）。

## 業務規則

### 下單的欄位檢查

errors 的 key 是欄位名稱；同一個 key 只回一則，依表格順序取第一個不符合的。
聯絡人、電話、地址、備註先去掉頭尾空白再檢查與儲存，長度看處理後的值；只有空白的備註存成 null。

| key | 規則 | 錯誤訊息原文 |
|---|---|---|
| `items` | 至少 1 項 | 購物車是空的 |
| `items` | 不超過 50 筆，同一個商品分多筆送來也各算一筆（`Order.MaxItems`） | 購物車最多 50 項商品 |
| `items` | 每一筆都要有內容（不是 `null`） | 商品資料不正確 |
| `items` | 每項數量大於 0 | 商品數量必須大於 0 |
| `items` | 每項數量不超過 99；同一個商品分多筆送來時看合計（`OrderItem.MaxQuantity`） | 每項商品數量不可超過 99 件 |
| `contactName` | 必填（只有空白也算沒填） | 請填寫聯絡人姓名 |
| `contactName` | 不超過 100 個字元（`Order.ContactNameMaxLength`） | 聯絡人姓名不可超過 100 個字元 |
| `contactPhone` | 必填；不檢查格式 | 請填寫聯絡電話 |
| `contactPhone` | 不超過 20 個字元（`Order.ContactPhoneMaxLength`） | 聯絡電話不可超過 20 個字元 |
| `streetAddress` | 必填 | 請填寫地址 |
| `streetAddress` | 不超過 200 個字元（`Order.StreetAddressMaxLength`） | 地址不可超過 200 個字元 |
| `memo` | 選填，不超過 500 個字元（`Order.MemoMaxLength`） | 備註不可超過 500 個字元 |
| `address` | 縣市代碼存在，且行政區屬於該縣市（見 [Addresses](Addresses.md)） | 縣市或行政區不正確 |

- `deliveryMethod`（配送方式）不檢查，收到什麼就存什麼。
- 欄位都通過後，若有商品 Id 從來不存在，回 `items`：「下列商品不存在：{Id, Id}」，列出的是商品 Id（沒有品名可列）。
  正常操作不會送出這種 Id；已下架、已軟刪除的商品回 409「已停售」（見下方「庫存」）。

### 金額

- 同一個商品分多筆送來時，合併成一筆明細。
- 單價取資料庫現價，不採用前端送來的任何金額（請求裡也沒有金額欄位）。
- 明細小計 = 單價 × 數量；訂單小計 = 各明細小計加總。
- 運費：小計滿 500 為 0，未滿為 60（[Pricing.cs](../../src/Konbini.Api/Features/Orders/Models/Pricing.cs)）。
- 合計 = 小計＋運費。
- 明細保存下單當時的商品名稱、單價、圖片，之後商品改價或改名不影響歷史訂單
  （[database-design「訂單快照」](../database-design.md#訂單快照)）。
- 寄送地址 = 縣市名稱＋行政區名稱＋地址，三段直接相連（例：「台北市中正區重慶南路一段 122 號」）。
- 下單的使用者取自 token，不接受前端傳來的使用者 Id。

### 庫存

- 欄位與商品都通過後，先檢查是否停售：有已下架或已軟刪除的商品時回 409，`items`：「下列商品已停售：{品名}、{品名}」，
  依送來的順序列出。停售和庫存不足同時發生時先回停售：停售的商品不管數量多少都要移除。
  前端會在送出前的校正先標示「已下架」，大多數情況不會走到這裡。
- 都在販售中才檢查庫存；同一個商品分多筆送來時看合計。
- 任何一項不夠就回 409，`items`：「下列商品庫存不足：{品名}（剩 N 件）、{品名}（已售完）」，依送來的順序列出；
  整筆訂單不成立，庫存不變。
- 庫存足夠時，扣庫存與建立訂單在同一個交易內。同時下單由資料庫的條件式更新判斷，不會超賣；
  檢查之後才被別人買走時一樣回 409，剩餘件數是重新讀出的值；這段時間商品被下架或刪除時回 409「已停售」。
- 決策與理由見 [DD-ORD-002](decisions/Orders.md#dd-ord-002庫存與扣庫存2026-11-18使用者決定claudemd-6庫存欄位與扣庫存交易)；
  交易的寫法見 [database-design「交易」](../database-design.md#交易)。

### 回應

| 情況 | 狀態碼 | 內容 |
|---|---|---|
| 成功 | 201 | Location 為 `/api/orders/{id}`；body 為 `{ "id": 123 }` |
| 檢查沒過、商品不存在 | 400 | ProblemDetails，`errors` 列出每個不符合的欄位 |
| 已停售、庫存不足 | 409 | ProblemDetails，`errors.items` 列出停售或庫存不足的商品 |
| 沒有登入或 token 失效 | 401 | 沒有內容 |

### 我的訂單

- 只列出自己的訂單，依建立時間新到舊（時間相同再依 Id），含明細，明細依下單時送來的順序排列；分頁規則見 [模組總覽「共同規則」](README.md#2-模組關係)。
- 每筆訂單回傳 `id`、`subtotal`、`deliveryFee`、`total`、`contactName`、`contactPhone`、`deliveryAddress`、
  `memo`、`createdAt`、`status`、`cancelledAt`、`items`；沒有配送方式、縣市與行政區代碼。

### 訂單明細

- 只能看自己的訂單。不存在、不是自己的、已軟刪除的訂單都回 404 ProblemDetails，`general`：找不到訂單
  （不回 403，不讓人分辨訂單是否存在）。
- 回傳內容與「我的訂單」中的一筆相同。
- 決策與理由見 [DD-ORD-001](decisions/Orders.md#dd-ord-001訂單明細2026-11-16使用者決定claudemd-6api-回應與-docsapi-conventionsmd-的落差)。

### 訂單狀態

```mermaid
stateDiagram-v2
  [*] --> Pending: 下單成功
  Pending --> Cancelled: 會員取消（歸還庫存）
  Cancelled --> [*]
```

| 狀態 | API 的 `status` | 畫面 | 可以取消 |
|---|---|---|---|
| 處理中 | `pending` | 處理中 | ✅ |
| 已取消 | `cancelled` | 已取消 | ❌（409） |

- 新訂單一律是處理中；既有訂單在導入時設成處理中。
- 已取消是終止狀態，不能改回處理中。
- `cancelledAt` 是取消的時間，沒有取消時是 `null`。
- 目前沒有出貨、完成等其他狀態，也沒有能改狀態的後台。

### 取消訂單

- 只有下單的本人能取消；只有處理中的訂單能取消；沒有時間限制。
- 不存在、不是自己的、已軟刪除的訂單回 404 ProblemDetails，`general`：找不到訂單（同訂單明細）。
- 已經取消過的訂單回 409 ProblemDetails，`general`：這筆訂單已經取消（不是冪等，重複取消不回 204）。
- 取消時每項商品的件數加回庫存；商品已軟刪除也照樣加回。改狀態與歸還庫存在同一個交易內。
- 同時送出兩次取消時，只有一次成功（204），另一次回 409，庫存只歸還一次。
- 決策與理由見 [DD-ORD-003](decisions/Orders.md#dd-ord-003訂單狀態與取消訂單2026-11-19使用者決定訂單與履約第三支)；
  交易的寫法見 [database-design「交易」](../database-design.md#交易)。

| 情況 | 狀態碼 | 內容 |
|---|---|---|
| 成功 | 204 | 沒有內容 |
| 不存在、不是自己的 | 404 | ProblemDetails，`general`：找不到訂單 |
| 已經取消 | 409 | ProblemDetails，`general`：這筆訂單已經取消 |
| 沒有登入或 token 失效 | 401 | 沒有內容 |

## 前端行為

- **進入結帳頁、我的訂單、訂單明細**：沒有 token 時導向 `/login?redirect=<原本的網址>`，登入成功後回到原本的頁面（見 [Auth](Auth.md)）。
- 這三頁在路由上標記 `requiresAuth`：停留在頁面時 token 失效（API 回 401），會提示「登入已過期，請重新登入」並導向 `/login`。
- **結帳頁**：
  - 購物車是空的時顯示「購物車是空的。」，不顯示表單。
  - 沒有配送方式的欄位，固定送 `deliveryMethod: 1`。
  - 選了縣市才載入該縣市的行政區，並清空已選的行政區。
  - 載入時校正購物車（見 [Cart「校正」](Cart.md#校正)），有變動時在合計上方列出。
  - 顯示「合計 NT$ X（實際金額以後端計算為準）」，X 是校正後的預覽金額，不含已售完、已下架的商品。
  - 購物車裡有已售完、已下架的商品時，顯示「購物車裡有已售完或已下架的商品，請先移除才能送出。」與「回購物車調整」，「送出訂單」停用。
  - 前端不檢查欄位，按「送出訂單」後由後端檢查；送出中按鈕停用。
  - 400 時把後端回傳的每則錯誤列在按鈕上方；沒有 errors 的失敗（連不到伺服器、500）顯示「訂單送出失敗，請稍後再試」。
  - 錯誤裡有 `items`（400 商品不存在、409 已停售或庫存不足）時，下方多一個「回購物車調整」連結，並重新校正購物車：
    數量降到庫存、售完與下架的商品標示出來，再按一次就能送出調整後的內容。
  - 成功時清空購物車，提示「訂單已送出」，導向該筆訂單的明細頁。
- **我的訂單**：載入中顯示「載入中…」；載入失敗顯示「暫時看不到訂單」與「重新載入」；沒有訂單時顯示「還沒有任何訂單。」。
  每張訂單顯示「訂單 #Id」（連到明細頁）、建立時間（台灣時間，格式 `2026/11/16 14:05`）、每項明細「品名 × 數量　NT$ 小計」、
  寄送地址、合計與「查看明細」按鈕；頁碼放在網址的 `?page=`。
  「訂單 #Id」旁邊顯示狀態標籤（白底，處理中是綠字、已取消是灰字）。列表沒有取消按鈕。
- **訂單明細**：
  - 依序顯示：
    - 「‹ 我的訂單」返回連結
    - 「訂單 #Id」、狀態標籤與建立時間
    - 已取消時：「已於 {時間} 取消」
    - 商品明細：圖片、品名（連到商品頁）、單價 × 數量、小計
    - 小計、運費、合計
    - 收件資訊：聯絡人、電話、寄送地址；有備註才顯示備註
  - 寬螢幕時，商品明細在左，金額與收件資訊在右；手機上由上往下排列。
  - 處理中的訂單在收件資訊下方有「取消訂單」按鈕。按下後先確認：
    「確定要取消訂單 #N 嗎？取消後無法復原。」，按鈕是「取消訂單」與「保留訂單」。
    - 成功時提示「訂單已取消」，重新載入明細（不換成轉圈）：標籤變成「已取消」，按鈕消失。
    - 失敗時提示後端的訊息（例：「這筆訂單已經取消」），並重新載入；連不到伺服器時提示「訂單取消失敗，請稍後再試」。
  - 載入中顯示轉圈。
  - 找不到（含網址的 Id 不是正整數）時顯示「找不到這筆訂單」與「回我的訂單」按鈕。
  - 載入失敗時顯示「暫時看不到這筆訂單」與「重新載入」按鈕。
- header 的「我的訂單」在取得使用者資料後才出現；頁尾的「查詢訂單」一律顯示。

## 尚未實作

- 結帳頁、我的訂單的 UI 規範（Element Plus、四種畫面狀態、`formatMoney`）：見 CLAUDE.md §6「前端 feature 頁面遷移到 UI 規範」。
- 出貨、完成等其他訂單狀態，以及改狀態的後台：CLAUDE.md §6「DDD 分層拆成多專案」的觸發條件。
- 付款、配送方式的選項：§6 沒有列。
