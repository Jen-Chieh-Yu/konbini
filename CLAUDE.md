# 專案決策紀錄

> 檔名是 Claude Code 的進入點慣例，**但內容對人與 AI 同等適用**，不是「給 AI 看的」。
> 接手者請直接讀，不要重新推導。

重點放在**決策與理由**，而非重述程式碼——「現況是什麼」讀程式碼就有，
「為什麼這樣做」讀不出來。

想改動這裡記錄的任何一項設計之前，先看它當初解決了什麼問題；
理由不成立了就該改，但要知道自己放棄了什麼。

---

## 0. 協作慣例

- **改檔前先出 diff 供審核**，不要直接動檔案
- Commit 遵循 Conventional Commits：type（與 scope）用英文、描述用繁體中文
- 回覆、報告與說明一律繁體中文（台灣用語）；程式碼識別字、指令、套件名維持原文
- 測試先由 AI 執行並檢查問題（含在瀏覽器實際操作畫面），沒問題再交給使用者執行：
  指令、測試項目、預期結果，以及畫面的操作流程（開哪個網址、依序做什麼、每一步該看到什麼）；
  使用者確認無誤才 commit，整體提交審核過才推送（流程見 §6「開發流程與提交順序」）
- 密鑰不進版控、不貼進對話。要看 `.env` 用只列 key 的方式：
  `grep -o '^[A-Za-z_][A-Za-z0-9_]*=' .env`
- 主分支為 **`main`**（GitHub 預設）
- GitHub 的操作名稱寫全名，與網頁介面一致：**Pull Request**（不寫 PR）、
  Branch protection、Merge。CI／CD 屬產業通稱，不在此限
- 文件分工：「怎麼做」寫 `README.md`，架構與技術的「為什麼」寫這裡，業務規則（各模組的現況規則與業務決策）
  寫 `docs/modules/`，各維護一份、不重複

---

## 1. 專案概觀

日韓零食電商專案。前後端分離。
**定位：學習與作品集用途，不做正式上線**——「有真實使用者才需要」的防護
（登入速率限制、正式資料備份、自動部署、監控堆疊）明確不做，清單見 §6；
擴充方向以練習價值取捨。

| 部分 | 位置 | 說明 |
|---|---|---|
| API | `src/Konbini.Api` | .NET 10 Minimal API，單一專案 Vertical Slice，端點以 `IEndpoint` 掃描註冊 |
| 前端 | `src/Konbini.Client` | Vue 3 + Vite + Pinia，`src/features/` 與後端同名分模組；不在方案檔內（沒有專案檔，由 Vite／Dockerfile 自行建置），Rider 以附加資料夾顯示 |
| 測試 | `tests/Konbini.Tests` | 單一測試專案，內分 `Unit/` 與 `Integration/` |

資料庫是 **PostgreSQL 18，隨 compose 啟動**（沒有既有的外部資料庫，自己帶最省事；
2026-11-02 由 MySQL 8.4 改用，理由見 §3）。主版本一律釘死（18 支援至 2030-11），不用 `latest`。
部署目標為 macOS（Apple Silicon）。程式碼放 GitHub。

請求路徑：`Endpoint → Command/Query Handler → Repository → AppDbContext`，
寫入經 `IUnitOfWork` 統一提交（2026-09-01 起，見 §2 Repository 節）。
Commands 改狀態、Queries 唯讀（Repository 內 `AsNoTracking` + 投影 DTO）。

---

## 2. 架構決策

### 為什麼是單一專案，不是 Clean Architecture 四層（2026-08-31 定案）

有評估過 Clean Architecture 四層（Domain / Application /
Infrastructure / Api），放棄，改為單一專案 + feature 資料夾：

- 本專案的規模是 6 個模組、二十餘個用例。攤到四個專案後，每個用例要跨三層
  碰 4–6 個檔案，抽象成本換不回等值收益。
- 實體沒有領域行為（貧血模型），業務規則是 CRUD + 驗證，
  Clean Architecture 保護的「複雜領域邏輯」在這裡不存在。
- Feature 切片已把程式碼按業務聚好類，**將來真要升級成多專案是「搬資料夾、調
  namespace」的機械性工作**，不是重寫——這是敢於先走小的底氣。

放棄的東西：編譯期強制的依賴方向（改靠資料夾紀律）。

### 為什麼不用 Controller、用 Endpoint → Command/Query → Handler（2026-08-31 定案）

- 每個用例自成一個單位，與 feature 切片對齊；Controller 會把整個模組的 action
  聚在一支類別裡，跟切片的方向相反。
- Commands / Queries 分開天然對齊 CQRS 語意：Queries 一律 `AsNoTracking` + 投影，
  Commands 才改狀態，審視與測試分工清楚。

### 為什麼不用 MediatR / FastEndpoints / AutoMapper（2026-08-31 定案）

規模不對等。手寫 `IEndpoint` + `ICommandHandler` / `IQueryHandler` 兩個介面
加組件掃描，總共 30–50 行，就得到同樣的「加檔案不改 Program.cs」擴展方式。
MediatR 已轉商業授權；AutoMapper 省下的 mapping 在這裡每個 feature 只有十幾行。
**引入門檻一律是「被 2 個以上使用者共用」**——這條紀律同時管
`Services/`、`Common/` 與任何新抽象（Repository 除外，見下節）。

### Repository：從「不用」改為「全面導入」（2026-09-01 變更決策）

初版決策是「repository 介面在 handler 直接吃 DbContext 也能測
（Testcontainers）的前提下是純儀式」。2026-09-01 反轉：全面導入 Repository，
分層照 `docs/api-conventions.md` 的
`Endpoint → Command/Query → Handler → Service → Repository`；
Service 僅在跨 Handler 共用業務規則時抽出、可略過，Repository 不略過。
Why：與規範文件一致、資料存取細節（分頁、投影、軟刪除過濾）集中一處、
分層練習價值。放棄的東西：每個用例多一層抽象與檔案的成本。
既有 handler 由 refactor 分支一次補齊，避免兩種寫法長期並存。

### 為什麼 Endpoint 直接注入 handler，不經 ISender（2026-11-04 記錄）

Endpoint 的參數直接寫 `ICommandHandler<TCommand, TResult>`／`IQueryHandler<,>`，由 DI 解析，
中間沒有 `ISender.Send(command)` 這類轉送層（dispatcher）。

- **ISender 的價值在 pipeline behavior**：耗時 log、稽核、驗證這類橫切關注點寫一次，所有用例都會經過。
  只加 ISender、不加 pipeline，換來的只有較短的 endpoint 參數。
- **現在不用的理由**：現有的橫切關注點都已有歸屬（例外→`GlobalExceptionHandler`、
  交易→handler 呼叫 `IUnitOfWork`、驗證→handler 回傳 Result）。多一層轉送的代價是 F12 追不到 handler，
  反射實作在漏註冊時要到執行時期才報錯。
- **導入前要先處理的事**：command／query 要實作 `ICommand<TResult>` 這類介面帶出結果型別，`Send()` 才推得出回傳值（尚未做）；
  想做統一的驗證 behavior，得先把各用例各自的 Result 型別收斂成泛型基底——已完成（2026-11-12，見下一節）。
- **先評估 endpoint filter**：Minimal API 內建的 `IEndpointFilter`（掛在 route group 用 `AddEndpointFilter`）
  也是 `next()` 式的管線，位在 endpoint 之前，不必改 handler 宣告。限制是它看到的是 endpoint 參數、不是 command 物件，
  而且只在 HTTP 路徑上生效。需求只跟 HTTP 請求有關時用它就夠，要包住 handler 本身才導入 ISender。
- **實作選項**：自己寫（練習價值最高）或 source generator 版的 Mediator（MIT，漏寫 handler 時編譯期報錯）；
  MediatR 為商業授權，理由同上方「為什麼不用 MediatR」。

放棄的東西：沒有用例層級的統一管線（HTTP 層的 middleware 照常運作，`GlobalExceptionHandler` 即掛在這裡），
日後要加包住 handler 的全域行為時，得一次改寫所有 handler 宣告與 Endpoints 檔。

### 用例結果：泛型 Result＋錯誤類型，失敗回 ProblemDetails（2026-11-12 定案）

原本每個用例各一個 Result（`AuthResult`、`LoginResult`、`CreateOrderResult`），沒有錯誤類型，可預期的失敗一律 400，
失敗時 body 帶出 `null` 欄位。改為 `Common/Abstractions/Result.cs` 的 `Result`／`Result<T>` ＋ `Error`
（Validation 400、Unauthorized 401、Forbidden 403、NotFound 404、Conflict 409），Endpoint 失敗時用 `ToProblem()`。
對照的寫法來自使用者另一個專案（`Result`＋`Error`＋各模組的錯誤目錄＋`ApiResponse` 信封），不取 `ApiResponse`。

- **時機在 Email 驗證之前**：驗證與重寄會有找不到、已驗證過、未驗證不能登入這類錯誤，先有錯誤類型就不必寫兩次。
- **失敗用 ProblemDetails，不用 `ApiResponse` 信封**：成功直接回資料是既有規範；ProblemDetails 與 `GlobalExceptionHandler`
  同一種格式，前端 `readApiErrors` 原本就讀 `errors`、沒有時讀 `title`，不用改。
- **errors 維持「欄位 → 單一字串」**：前後端都假設一欄一則訊息；不用 ASP.NET `ValidationProblemDetails` 的字串陣列。
- **沒有錯誤代碼（`Code`）**：前端用狀態碼加欄位 key 就能分辨。要分辨同一個狀態碼的不同原因時
  （例：Email 驗證的「未驗證」），先看 403 夠不夠，不夠再用 ProblemDetails 的 `type` 放代碼。
- **沒有 Failure（500）類型**：非預期錯誤照樣走例外，交給 `GlobalExceptionHandler`。
- **Email 重複回 400 不回 409**：409 要等格式檢查都通過才查重複，使用者得改兩輪，也違反「送出時一次列出」（見「表單錯誤」）。
  409 留給狀態衝突（重複下單、庫存不足）。
- **登入失敗回 401，已登入的操作不回 401**：前端攔截器收到 401 會登出，所以改密碼的「目前密碼錯誤」回 400。
- **只有會失敗的用例回 Result**：列表與代碼表直接回資料，包一層只是儀式。
- **業務錯誤集中在 `{Feature}Errors`，欄位檢查的訊息留在 Handler**：業務錯誤會被多處回傳（「找不到使用者」有兩個用例），
  集中後測試可以比對錯誤本身、不比對字串；欄位檢查的訊息一條規則只用一次，寫在規則旁邊才看得出檢查什麼，
  比照對照專案把欄位訊息留在 Validator 的做法。同一條欄位檢查有 2 個以上的用例時（Email 的必填、長度與格式；確認密碼），
  規則與訊息一起抽到 `Models` 的 Policy，照 `PasswordPolicy` 的形狀（2026-11-23）。
- **只做轉換失敗的 `ToProblem()`**：成功有 200、201、204 三種形狀，各 Endpoint 明寫比包裝成 `ToSuccessResult` 好讀。

放棄的東西：沒有機器可讀的錯誤代碼；errors 與 ASP.NET 標準的 `ValidationProblemDetails` 不相容；
API 回應格式改變（成功不再帶 `success`、註冊與改密碼改回 204、下單 201 只回 `{ id }`），前後端同一個 Pull Request 上線。

### 為什麼 feature 內部用技術類型資料夾（Models/Commands/Queries/Endpoints）（2026-08-31 定案）

與「每用例一資料夾」二選一。選這個是因為：每 feature 一支 `XxxEndpoints.cs`
一眼看到模組全部路由，最利於掌握模組全貌；配套緩解措施是
**Command/Query + Handler + Response 強制同檔**，否則一個操作橫跨三個資料夾
會稀釋切片的好處。空資料夾不預建。

### 前端 feature 佈局（2026-08-31 定案）

比照 SmartPedestrianSafety 的 Client 慣例（與另一專案切換零心智負擔）：
feature 用 PascalCase；內部分 `api/{constants,interfaces,services}`、
`components`、`composables`、`stores`（useXxxStore）、`views`（XxxView）；
共用層在 `shared/`（axios 實例在 `shared/api/axios.ts`）；
路徑別名 `@` / `@shared` / `@features`。

Why：view 永遠透過 service 拿資料（axios 細節不外洩到元件）、DTO 型別集中一處
與後端契約對齊、API 路由常數化避免字串散落。資料夾一樣按需建立——
Cart 沒有 api/、目前多數 feature 沒有 components/，有第一個檔案才出現。
整個 app 共用的版面（後台的 `AdminLayout`）放 `src/layouts/`：它會用到 Auth 的 store 與 router，
不能放 `shared/`（`shared/` 不依賴 feature）；後台的頁面照樣放在各 feature 的 `views/`（例：`AdminProductsView`）。

UI 元件庫用 **Element Plus**，走 unplugin 按需自動引入：template 直接寫
`<el-xxx>`、程式碼直接用 `ElMessage`，不需手動 import，打包只含用到的元件。
★ 產生的 `auto-imports.d.ts` / `components.d.ts` **要進版控**——CI 的
`vue-tsc` 先於 build 執行，沒有這兩個檔型別檢查會報 Cannot find name。
zh-TW 語系由 App.vue 的 `<el-config-provider>` 統一設定。

### 表單錯誤：按送出才檢查，錯誤用 modal（2026-11-11 暫定）

登入、註冊只在按送出時檢查：前端 rules（必填、格式）沒過，或伺服器回了錯誤，都用 `ElMessageBox`
彈出 modal 列出，同時在欄位下方標示；修改某一欄時清掉那一欄的錯誤，下次送出再檢查。

- **為什麼按送出才檢查**：原本離開欄位就檢查，清空重打時馬上出現「請輸入…」，使用者還沒打算送出就看到錯誤（驗收時回報）。
- **為什麼用 modal**：原本的 `ElMessage` 會自己消失，登入失敗時來不及對照著改；modal 要按按鈕才關。
- **為什麼欄位下方也留一份**：只放 modal 的話，關掉之後就不知道要改哪一欄，也違反 ui-guidelines 的「錯誤指到具體欄位」。
- **密碼規則前後端各一份**：輸入時要顯示強度、送出時要列出缺少哪些條件，前端得自己判斷，
  所以 `passwordRules.ts` 複製了後端的 `PasswordPolicy`；後端仍會再檢查一次，前端算錯也不會放行。
- **用 ElMessageBox，不引入 modal 套件**：已經安裝、主題色已接上 `--kb-*`，焦點鎖定與 Esc 關閉都是現成的。

放棄的東西：沒有即時檢查，格式打錯要按送出才知道；錯誤在 modal 與欄位各出現一次；每次失敗都要多按一下才能繼續輸入；
密碼規則有兩份，改規則時要記得兩邊一起改。
暫定：之後有其他表單（Email 驗證、改密碼）時再檢視一次。

### 路由風格（2026-08-31 定案）

一律 REST 資源風格、複數名詞（`GET /api/products`、`POST /api/orders`），
不用 RPC 動詞路由（`GetProducts`、`CreateOrder`）。Why：資源風格讓
HTTP 動詞承載語意，路由表可預測；契約一旦對外公開，改風格就是 breaking change，
所以第一天就定下來。

### 方案檔改用 `.slnx`（2026-11-02 定案）

`Konbini.sln` 改為 XML 格式的 `Konbini.slnx`（`dotnet sln migrate` 轉換），不並存。

- **可讀、可手改**：沒有 GUID 與組態對照表，方案結構就是資料夾與路徑；diff 一眼看得懂。
  VS 拖曳調整方案資料夾後沒有寫回 `.sln` 時，`.slnx` 可以直接改檔。
- **前端不放進方案檔（2026-11-02 變更）**：原本以 VS 的網站專案節點（`Type="Website"`）
  顯示前端，但 Rider 會把它當成 ASP.NET 網站載入而失敗（`Unable to load Web site`）。
  主要 IDE 改為 Rider 後拿掉這個節點，改用 Rider 的 **Attach Existing Folder**；設定存在
  `.idea/.idea.Konbini/.idea/indexLayout.xml` 並進版控，換機器開啟即附加。
  放棄的東西：VS 方案總管不再列出前端，要看前端檔案改用資料夾檢視（容器偵錯改用 Rider 的
  `.run/compose.run.xml`；dcproj 保留給使用 VS 的人）。
- **不並存 `.sln`**：根目錄有兩個方案檔時，不帶路徑的 `dotnet` 指令會因為不知道選哪個而失敗。
- **dcproj 不會讓 CLI 建置失敗**：2026-11-02 實測，Windows（已裝 VS）與 Linux（`sdk:10.0` 容器）
  裸建 `.sln`、`.slnx` 都成功——dcproj 的 `Microsoft.Docker.Sdk` 由 NuGet 還原，在 VS 以外建置時不做事。
  原本「裸建必炸」的前提已不成立（§4、§6 同步修正）；建置與測試仍指定專案路徑，理由見 §6。

放棄的東西：較舊的工具打不開。需要 Visual Studio 2022 17.13 以上（早期版本須開啟預覽功能）、
Rider 2024.3 以上、.NET SDK 9.0.200 以上（本專案 `global.json` 為 10.0.x，已滿足）。

### Rider 執行設定進版控（2026-11-03 定案）

`.run/` 放四個共用執行設定：**Konbini.Api**（本機 API）、**api + postgres（容器）**、**postgres**、**mailpit**（2026-11-12 新增）。

- **放 `.run/`，不留在 workspace.xml**：workspace.xml 是個人檔、不進版控，容器設定記的是絕對路徑；
  `.run/*.run.xml` 用 `$PROJECT_DIR$`，clone 下來就有。勾 Store as project file 的設定由 Rider 寫到這裡。
- **本機 API 的 Before launch 先起 postgres 與 mailpit**：省掉「忘了起資料庫」這一步（mailpit 同理，2026-11-12）。以設定名稱參照，改名要一起改。
- **前端不做成執行設定**：維持終端機 `npm run dev`。compound 一鍵全起要多維護一組參照，
  換回的只是少開一個終端機。
- **Docker Desktop 的啟動不放共用設定**：External Tools 存在使用者層級，共用設定引用它，換電腦就斷；
  改建議勾 Docker Desktop 的登入時啟動。

放棄的東西：兩種模式共用 5214（見 §4），切換時要自己確認 api 容器已停止，沒有自動互斥。

---

## 3. 資料與機密

### 設定的來源（2026-08-31 定案，2026-11-12 本機改讀 `.env`）

| 情境 | 來源 |
|---|---|
| 容器 | `.env` →（compose `environment:`）→ 環境變數 `ConnectionStrings__DefaultConnection` |
| 本機 `dotnet run`（Development） | 同一份 `.env`，由 `LocalDotEnv` 讀取並對應成 .NET 設定鍵；已設定的環境變數優先 |
| 非機密的共用預設值 | `appsettings.json`（進版控，本身就是範本；鍵一覽見 `docs/configuration.md`） |

`appsettings.json` 與程式碼中不出現任何機密。repo 裡只有一份 `.env` 是刻意的
——`.env` 檔越多，誤 commit 的面越大；專案要放 GitHub，這條紅線
比一般專案更硬。

**本機改讀 `.env`、不用 user-secrets（2026-11-12 變更決策）**：

- **兩份要手動保持一致**：原本 `.env` 與 user-secrets 各存一份資料庫密碼和 JWT 金鑰，
  兩邊不一致是本機最常見的錯誤。改成一份檔案，容器與本機讀同一組值。
- **只在 Development、往上找得到 `Konbini.slnx` 時才讀**：部署的容器裡沒有這個檔，不受影響。
- **插在環境變數之前**：Rider、CI 或終端機臨時設定的值仍然可以覆寫，行為和 compose 一致；
  容器偵錯（Fast mode）掛載原始碼時就算讀得到 `.env`，compose 注入的值也會蓋過它。
- **自己解析、不用 DotNetEnv**：套件預設把值寫進行程的環境變數（子行程會繼承，也會打亂覆寫順序），
  而且只有 `Program.cs` 一個使用者。
- **不改成 `appsettings.example.json`**：`appsettings.json` 沒有機密，只放所有環境共用的預設值；
  移出版控後，CI 與映像建置拿不到 `Jwt:Issuer`、`Jwt:Audience`。

放棄的東西：`.env` 的鍵名不是 .NET 格式，新增本機要讀的機密時，`LocalDotEnv` 也要加對應；
連線主機寫死 `127.0.0.1:5432`，資料庫不在那裡時要用環境變數覆寫 `ConnectionStrings__DefaultConnection`；
舊機器殘留的 user-secrets 不會自動清除（不再讀取，不影響）。

⚠️ **compose 的 `.env` 只做 `${}` 替換，不會自動注入容器**，要進容器的鍵
必須在 `environment:` 明寫，且用 .NET 設定鍵格式（`__` 雙底線）。

### 資料庫帳號（2026-08-31 定案）

應用程式一律使用專屬帳號 `konbini`
（volume 首次初始化時由 `docker/postgres/init/01-create-app-user.sh` 依 `.env` 的
`APP_DB_USER` / `APP_DB_PASSWORD` 建立，並擁有 `APP_DB_NAME` 資料庫），
**不使用超級使用者**（PostgreSQL 映像的 `POSTGRES_USER`）。Why：最小權限——連線字串萬一外洩，賠掉的是單一資料庫的
存取權，不是整台資料庫伺服器。

### 改用 PostgreSQL（2026-11-02 變更決策）

初版用 MySQL 8.4（Pomelo provider）。改用 PostgreSQL 18（Npgsql provider）：

- **provider 跟不上 EF Core**：Pomelo 停在 EF Core 9，整個專案被迫停在 9；
  它帶進的 `MySqlConnector` 2.4.0 有已知弱點（NU1902），只能等上游。Npgsql 與 EF Core
  同步發版，換過去即升到 EF Core 10。
- **免費雲端資料庫的選擇**：Neon、Supabase 等免費方案以 PostgreSQL 為主，日後練習部署可直接沿用。
- **命名改 snake_case**（`EFCore.NamingConventions`）：PostgreSQL 會把未加引號的識別字轉小寫，
  PascalCase 欄位手寫 SQL 時都得加雙引號；與 `docs/database-design.md` 的命名規則一致。
- **比對區分大小寫**：MySQL 的預設定序不分大小寫，PostgreSQL 會分。Email 改為寫入與查詢前
  正規化成小寫（`User.NormalizeEmail`，不依賴資料庫定序）；商品搜尋改用 `ILike`。

放棄的東西：既有 MySQL 開發資料不轉移（`EnsureCreated` 與種子資料可隨時重建）；
`.env` 與 user-secrets 的鍵名改變，每台機器要重設一次（README「初次設定」）。

### 稽核欄位與 EF Migrations（2026-11-09 定案）

- **攔截器填欄位，不放 UnitOfWork**：種子資料不經過 UnitOfWork，攔截器才涵蓋所有寫入。
- **`CreatedBy`／`ModifiedBy` 可為 null、沒有外鍵**：註冊與種子資料沒有登入身分；
  稽核紀錄不該因為使用者資料異動而受牽連。
- **軟刪除用 `HasQueryFilter`**：新查詢不會忘記過濾，例外才用 `IgnoreQueryFilters`。
  商品另有「只留上架中」的 filter，兩個都具名（EF Core 10），後台只略過上架的那一個（2026-11-25，見 `docs/database-design.md`「上下架」）。
- **API 的 `createdAt` 不改名**：`CreatedOn` 是資料庫與 Entity 的命名，改 API 只是多一次破壞性變更。
- **啟動時自動套用 Migration**：單一 API 實例、不正式上線，不需要獨立的遷移步驟。

放棄的東西：`EnsureCreated` 建的資料庫要重建一次；軟刪除的 Email 仍佔著唯一索引；
`Remove()` 不會自動轉成軟刪除，要等第一個刪除功能再決定。

### 扣庫存用條件式 UPDATE（2026-11-18 定案）

下單時以 `ExecuteUpdateAsync` 執行 `UPDATE products SET stock = stock - @q WHERE id = @id AND stock >= @q`，影響 0 筆就是庫存不足，
和建立訂單包在 `IUnitOfWork.BeginTransactionAsync` 開的交易裡。寫法見 `docs/database-design.md`「交易」，業務規則見 DD-ORD-002。

- **不用 xmin 樂觀鎖**：同一列被別人改過就算衝突，即使庫存其實還夠也一樣，要另外寫重試。
  條件式 UPDATE 由資料庫在一個陳述式裡判斷「夠不夠」和「扣掉」，不用重試。
- **不用 `SELECT … FOR UPDATE`**：EF 沒有對應的 LINQ，要用 `FromSql` 手寫 SQL；查詢與更新一律用 EF 語法撰寫（使用者決定）。
- **`IUnitOfWork` 加 `BeginTransactionAsync`**：`ExecuteUpdate` 立即執行、不等 SaveChanges，要和訂單一起成立或一起取消，得明確開交易。
  回傳自己的 `IUnitOfWorkTransaction`，Handler 與測試不依賴 EF 的 `IDbContextTransaction`。
- **依商品 Id 由小到大扣**：兩筆訂單同時扣多項商品時，才不會各自鎖住一項、等待對方而死結。
- **先用讀出的庫存檢查一次**：大部分的庫存不足不必開交易就能回 409，條件式 UPDATE 只負責擋同時下單。
- **不抽 Service**：扣庫存（下單）與還庫存（取消訂單，2026-11-19）是兩個操作，各只有一個使用者，共用的只有「依商品 Id 由小到大」的排序，沒有達到「2 個以上使用者共用」的門檻（2026-11-19 評估）。
- **資料庫加檢查約束 `stock >= 0`**：程式寫錯時的最後一道防線。

放棄的東西：`ExecuteUpdate` 不經過 `AuditInterceptor`，`modified_on`、`modified_by` 要在 Repository 自己設；
多一層交易介面，所有 `IUnitOfWork` 的假物件都要實作；檢查約束的條件是 SQL 字串（EF 沒有 LINQ 寫法，唯一的例外）。

### 資料表文件自動產生，中文說明寫在 HasComment（2026-11-18 定案）

`docs/database/` 由測試從 `AppDbContext` 的設計時期模型產生（`tests/Konbini.Tests/Unit/Diagrams/`）：
總表 `README.md`（各表一句話說明與連結、完整關聯圖），以及每張資料表一個檔（相鄰的關聯、欄位）。

- **自動產生、由測試比對**：手畫的關聯圖改了 Entity 就會過時，而且沒有人會發現。產生結果和檔案不同時後端測試失敗，CI 與 pre-push 都會擋。
  不另寫腳本：重新產生就是設 `UPDATE_DIAGRAMS=1` 跑同一個測試，失敗訊息直接印出 PowerShell 與 bash 的指令。
- **一張表一個檔，手寫與自動產生用註解標記分開**：聚合邊界、沒有外鍵或存快照的理由寫在表旁邊才會有人看；
  重新產生只換掉兩行標記之間的內容，下半部手寫的「說明」不會被蓋掉。資料表刪掉後，舊檔不會自動刪（裡面可能有手寫內容），測試會列出來由人處理。
- **中文名稱用 `HasComment()`**：說明同時寫進資料庫，Rider、DBeaver 看到的是同一份。不用 XML 註解，因為資料庫看不到，產生器還要另外讀 XML 文件。
  測試規定每個資料表與欄位都要有說明。
- **只存 Id 的欄位要列進允許清單**（`LooseReferenceTests`）：忘了建外鍵時，建置與其他測試都不會發現；清單逼著寫下原因。
- **`created_by`、`modified_by` 不畫線**：每張表都有，畫出來整張圖都會連到 users。
- 比照另一專案的 `EntityDiagramGenerator`；這裡只有一個 DbContext，拿掉聚合分組與總覽。

放棄的東西：多一個只加說明的 Migration；之後改說明文字也要產生 Migration；新增欄位一定要寫說明，否則測試失敗；
測試建模型的命名規則和 `Program.cs` 各寫一份，改其中一邊時要一起改；資料表檔的兩行標記不能刪，刪了測試會失敗。

### 為什麼資料庫放進 Docker（2026-08-31 定案）

沒有既有的外部資料庫，要的是「clone 下來 `docker compose up` 就有完整環境」
——專案公開在 GitHub，這句話就是別人能不能跑起來的分界。
資料以 named volume 持久化；真要保資料，`pg_dump` 排程比容器存廢可靠。

---

## 4. Docker 與部署

### compose 檔案佈局（base + override + prod，外加 dcproj）（2026-08-31 定案）

初版設計是「兩份獨立檔案、預設檔只放無害的 mysql」。後來為了 **VS F5 容器偵錯**
改為現制——這是一次明確的取捨變更，代價要記著：

- `docker-compose.yml`（base：api + postgres + mailpit）+ `docker-compose.override.yml`
  （偵錯環境變數與埠）：VS 以 `docker-compose.dcproj` 為啟始專案按 F5 時啟動，
  偵錯器附加進 api 容器；Rider 的「api + postgres（容器）」用同一組檔案達到相同效果（2026-11-03）。
  api 對外固定 `5214:8080`，**與本機執行同一個埠**，
  所以 vite proxy 與 Scalar 網址在容器內外兩種模式下通用。
- `docker-compose.prod.yml`：部署專用，自包含四個服務（client + api + postgres + mailpit），
  不與 base 合併、必須明確 `-f` 指定。
- 只要資料庫與收信（本機熱重載模式）：`docker compose up -d postgres mailpit` 指定服務名。

**接受的代價**：① ~~dcproj 只有 Visual Studio 認得，CLI 裸建 sln 會失敗~~
——2026-11-02 實測已不成立（SDK 10 在 Windows 與 Linux 都能裸建，見 §2 `.slnx` 節），此代價不存在；
② 預設檔不再無害：誤打 `docker compose up` 會建置並啟動 api + postgres + mailpit 的
Development 組合（仍不含 client、不是部署佈局）。
③ dcproj 與 Windows/VS 綁定；macOS 上用 Rider/VS Code 時忽略它即可，
compose 檔本身與部署流程完全跨平台。

Dockerfile 為此加了 `base` 階段（VS 與 Rider 的 Fast mode 偵錯都只建 base 層、原始碼用掛載），
對 prod 建置行為無影響。

### API 映像只帶目標架構的原生檔（2026-11-18 定案）

圖形驗證碼用的 SkiaSharp 帶有原生檔。Dockerfile 的 publish 原本不指定 RID，所有平台的原生檔都會放進映像，
Windows 版還附帶各約 96 MB 的除錯符號：發佈輸出從 19 MB 變成 498 MB。改成依 `TARGETARCH` 指定
`linux-x64`／`linux-arm64`（framework-dependent，`--self-contained false`）後是 31 MB。

- **用 `TARGETARCH`，不用 `uname -m`**：BuildKit 依建置平台帶入，跨平台建置（`--platform`）時也正確；CI 的 matrix 本來就各在原生機器上建置。
- **只改 publish**：本機建置、測試與 CI 的後端 job 不指定 RID，各平台的原生檔都在，Windows、macOS、Linux 都能直接跑。
- **SkiaSharp 兩個套件的版號釘死、一起升級**：受管理層與原生層一一對應，版號不同時執行期才會出錯。
  Linux 用 `NativeAssets.Linux.NoDependencies`：不依賴 fontconfig，`aspnet:10.0` 不用多裝套件（驗證碼的字形是自己畫的，不需要字型）。

放棄的東西：需要 BuildKit（Docker 23 起預設），舊的 builder 建置時會失敗並提示；只支援 amd64、arm64。

### 對外入口是 nginx（2026-08-31 定案）

nginx（client 容器）是唯一入口：SPA 靜態檔 + `/api` 反代。
**api 容器不映射主機埠**——沒有任何外部程序需要直連 API，
不開埠就是最小攻擊面。

附帶效果：前端打相對路徑 `/api`，瀏覽器端無跨域，**不需要維護 CORS 白名單**
（開發環境由 vite proxy 承擔同樣角色）。

### 收信用 Mailpit，部署佈局也放（2026-11-12 定案）

開發與部署環境都用 Mailpit（`axllent/mailpit:v1`，主版本釘死、原生 arm64）收下 API 寄出的所有信，在網頁上看信、點連結。

- **不寄到真實信箱**：開發與測試會寄信給 `t<亂數>@example.com` 這類測試地址；接真的 SMTP 服務要多管一組帳密（機密），
  地址打錯就會寄到別人手上。Mailpit 不轉寄，也不需要帳密。
- **部署佈局也放**：專案不正式上線（§1），部署只是演練，沒有真的收信對象。未完成 Email 驗證的帳號不能登入，
  部署佈局看不到信就沒有人能完成註冊，所以收信畫面要開給部署機本機。
- **收信畫面只綁本機**：開發 `127.0.0.1:8025`、部署 `127.0.0.1:8026`。部署改用 8026，是為了和開發環境同時執行
  （兩者本來就是分開的 compose 專案）。SMTP（1025）在部署佈局只走 compose 內部網路；開發環境綁 `127.0.0.1:1025`，給本機執行的 API 用。
- **不掛 volume**：信只用來點連結，重建容器時清空可以接受。
- **寄信設定鍵與 api 的 `depends_on` 跟 Email 驗證一起加入**：沒有程式讀的設定鍵打錯也不會報錯，
  要和讀它的程式一起加入、一起驗證（2026-11-12 已隨 Email 驗證加入，鍵名見 `docs/configuration.md`）。

放棄的東西：部署佈局寄不出真實信件，定位改為正式上線時要換成真的 SMTP 服務（與 §6「明確不做」同樣是上線前檢查項目）；
多一個容器要跟著升版；信件不保存。

### macOS（Apple Silicon）（2026-08-31 定案）

.NET、nginx、PostgreSQL 18 官方映像與 Mailpit 皆原生 arm64；若遇到沒有 arm64 的映像，
**不要用 `platform: linux/amd64` 硬撐**（走 Rosetta，效能差且偶有 I/O 問題），
換 tag 或換映像解決。

---

## 5. 認證與狀態

### 為什麼是 JWT，不是 Session（2026-08-31 定案）

前後端分離下 cookie-based Session 的 SameSite / 跨域配套成本高於 JWT，
且 API 無狀態化之後容器可以隨意重建，不用煩惱 session 黏著或外部 session store。

### 購物車放前端，不放伺服器（2026-08-31 定案）

購物車狀態存於 Client 的 Pinia（+ localStorage 持久化），
**下單時才把內容送進 `CreateOrderCommand`，由後端重新驗證與計價**。
Why：匿名訪客的購物車不值得佔資料庫或伺服器記憶體；而金額與庫存不信任
前端送來的數字，是下單當下後端算了才算數——狀態放前端、裁決權放後端，
兩者不衝突。

**購物車校正用商品列表的 `ids` 篩選，不做試算端點（2026-11-20）**：購物車頁與結帳頁載入時以
`GET /api/products?ids=` 取現價與庫存，前端自己重算預覽金額。後端只回價格與庫存，計價仍然只有下單一處；
試算端點（`POST /api/orders/quotes`）要把 `CreateOrderHandler` 的合併與計價抽成共用，換來的只是運費規則少一份。
放棄的東西：運費規則前後端各一份（同 `Pricing.cs` 與 `useCartStore` 的常數），之後有折扣、優惠券時要重新評估試算端點。
業務規則見 `docs/modules/decisions/Cart.md` DD-CRT-001。

### 密碼（2026-08-31 定案）

以 `Common/Auth` 的 PasswordHasher 雜湊儲存（PBKDF2 或 BCrypt），
明碼與可逆加密都不允許。JWT 簽章金鑰走 `.env` 的 `JWT__Secret`，空值時
API 啟動即失敗（fail fast，不要帶病上線）。

### 角色與後台權限（2026-11-19 定案）

`users.role`（顧客、管理員）＋一個 `Admin` policy，掛在 `/api/admin` 的 route group。業務規則見 `docs/modules/decisions/Auth.md` DD-AUT-004。

- **角色每次從資料庫查，不放 JWT**：JWT 發出後收不回來，角色放進 token，撤銷管理員要等 8 小時才生效。
  `docs/api-conventions.md` 原本寫「token 放使用者 id、角色」，一併改掉。
- **用 policy 的 `AuthorizationHandler`，不用 `IClaimsTransformation`**：後者對每個帶 token 的請求都會執行（下單、我的訂單也多查一次），
  同一個請求還可能執行多次；policy handler 只在掛了 Admin policy 的端點執行。
- **一個 policy，不依能力拆**：角色只有兩種，「管理庫存」「管理訂單」都對到 Admin，沒有過「2 個以上使用者共用」的門檻。
  出現第二種後台角色時再拆，只改 route group 上的 policy 名稱。
- **`MapAdminGroup` 加上掃描測試**：前綴與 policy 一次掛好，漏掛的話任何登入的人都能用後台；
  `AdminEndpointPolicyTests` 用 `MapEndpoints` 掃描實際註冊的路由，不啟動伺服器、不連資料庫。
- **403 用 ProblemDetails**：預設的 403 沒有內容，換掉 `IAuthorizationMiddlewareResultHandler`，和 Handler 回的錯誤同一種格式。
- **第一個管理員由 `Admin:Email` 在啟動時設定**：密碼不進設定檔；只升已完成 Email 驗證的帳號，只升不降。
  寫在 `DataSeeder`：已經是每次啟動都會執行、處理初始資料的地方。
- **後台和前台同一個網站**：另開網站要重新設定 axios、登入、Element Plus 主題與部署；後台頁面 lazy load，前台不會下載。

放棄的東西：每個後台請求多一次查詢；前台端點不查帳號是否還在，軟刪除的帳號拿著未過期的 token 仍然能下單；
撤銷管理員只能改資料庫。

---

## 6. 分支與 CI/CD

CI 已於專案初始化時導入（GitHub Actions，`.github/workflows/ci.yml`）：
三個平行 job——後端 build+test、前端 lint＋排版＋type-check＋build、Dockerfile 驗證。
內容見 `README.md`「測試 → CI」，這裡只記設計理由：

- **為什麼初期就上 CI**：導入條件「測試專案有實際內容」已成立；
  且 CI 在 Linux/UTC/Release 下執行，能抓 Windows 開發機看不到的問題
  （檔名大小寫、時區、漏 commit 的檔案、Dockerfile 失效）。
- **為什麼指定專案路徑、不建方案檔**：範圍明確——CI 要的是 Api 與測試專案，方案檔另含
  dcproj，建它只是多做事。原本的理由「dcproj 讓裸建必炸」2026-11-02 實測已不成立。
- **為什麼 `vue-tsc` 從第一天就阻擋**：目前型別錯誤為 0，此時設阻擋的
  成本是零；等錯誤累積後再想擋，就得先還債。
- **為什麼前端 ESLint＋Prettier 的門檻也是 0、從第一天就阻擋（2026-11-12 定案）**：理由同上，導入時只有 3 個 lint 錯誤，當場修掉。
  參照的另一專案先開 ESLint、Prettier 規則關著，累積約 1,500 處排版差異至今沒開——越晚導入越貴。
  警告也擋（`--max-warnings 0`）：vue recommended 的規則大多是 warn 等級，不擋就會一直累積。
  - **規則組**：`eslint-plugin-vue` 的 `flat/recommended`＋`@vue/eslint-config-typescript` 的 `recommended`。
    導入時三種等級（essential／strongly-recommended／recommended）的錯誤數相同，選最嚴的不多花成本。
    需要型別資訊的 `recommendedTypeChecked` 不開：lint 會變慢、設定變多，等有需要再評估。
  - **排版只交給 Prettier**：`@vue/eslint-config-prettier/skip-formatting` 關掉 ESLint 的排版規則，Prettier 另外跑 `format:check`；
    不用 `eslint-plugin-prettier`，lint 的輸出只講程式問題。
  - **Prettier 的選項從既有程式碼推出**：不加分號、單引號、尾逗號；`printWidth: 100`
    （導入時 80／100／120 分別改到 25／17／13 個檔案，100 是改動量和並排 diff 可讀性的折衷）。
    版本釘死、不加 `^`：Prettier 的小版本也可能改變排版結果，本機和 CI 要是同一版。
  - **前端檔案強制 LF**（`.gitattributes` 的 `src/Konbini.Client/** text=auto eol=lf`＋`endOfLine: 'lf'`）：
    Windows 的 `core.autocrlf` 會讓工作目錄變成 CRLF，`format:check` 就會在 Windows 失敗、Linux 通過。
    `endOfLine: 'auto'` 也能讓兩邊一致，但等於不檢查換行；選和 `*.d.ts` 同一套做法。
  - **不需要 unplugin-auto-import 的 `eslintrc` 選項**：typescript-eslint 對 `.ts`／`.vue` 關掉 `no-undef`（型別檢查已涵蓋），
    自動引入的 `ElMessage` 不會被誤報。
  - **CI 前端 job 的名稱不改**：名稱是必過檢查，改名後 ruleset 會永遠等不到結果。ESLint、Prettier、型別檢查其中一項失敗時，
    其他兩項照跑，跑一次就看到全部問題。

  放棄的東西：導入時整個前端要格式化一次（獨立一個 `style(client)` commit），當時進行中的前端分支合併 main 時會有排版衝突，
  所以等它們合併後才產生格式化 commit；各台 Windows 機器第一次拉下來要 `npm install`、執行一次 `npm run format` 把工作目錄的 CRLF 換成 LF，再 `git add` 一次
  （`core.autocrlf=true` 時，只換了換行的檔案會被列成已修改，內容其實和版控相同），步驟見 README。
- **為什麼 `*.md` 與 `docs/` 不觸發**：文件變更跑建置是純浪費（`docs/mockups` 的 HTML 草稿也屬文件）。
- **為什麼檢查待產生的 Migration（2026-11-12 定案）**：API 啟動時自動套 Migration（§3），改了 Entity 卻忘了
  `migrations add`，本機與單元測試都不會發現，要到打包的冒煙測試或欄位不存在的 500 才知道。
  `has-pending-model-changes` 只比對模型與快照、不連資料庫；`Program.cs` 在 `Build()` 前就檢查連線字串與
  `Jwt:Secret`，所以 CI 與 hook 都自己給假值（不是機密），本機沒有 `.env` 也能檢查。
- **為什麼測試結果用 GitHubActions logger、每個 job 設逾時（2026-11-12 定案）**：原本測試失敗要下載 trx 才知道是哪一個；
  logger 把失敗標到檔案行號、結果寫進 Summary（trx 仍在失敗時上傳）。未設 `timeout-minutes` 時卡住的 job 會跑滿 360 分鐘，
  同分支的下一次推送也得等它被取消。逾時只防卡住，數值抓實際時間的 3–5 倍。
- **為什麼 SDK 與 Node 版本由專案檔決定（2026-11-02 定案）**：.NET SDK 讀 `global.json`、
  Node 讀 `src/Konbini.Client/.nvmrc`，CI 不再寫死版本——本機與 CI 只有一個來源，升版只改一處。
  Node 統一為 24（Active LTS）：原本本機 24、CI 與 Dockerfile 22，三處不一致。
  Dockerfile 讀不到 `.nvmrc`，升版時要一起改（Dockerfile 內有註解提醒）。
  `setup-dotnet` 會依 `rollForward: latestFeature` 裝 10.0 頻道的最新版（2026-11-02 實測為 10.0.403），
  與本機「用已安裝的最新 10.0.x」行為一致。
- **為什麼 concurrency 取消舊執行**：同分支連續推送只有最新一次有意義。
- **為什麼加 workflow_dispatch（2026-09-02 定案）**：原本四種觸發條件全綁在
  git 事件上，想在「沒有新 commit」時跑一次 CI 只能推空 commit 汙染歷史。
  最實際的用途是重新產出過期的 artifact（保留 30 天）——選 `v*` 標籤手動執行，
  不必刪標籤重推，而刪標籤重推正是「不改動歷史」這條紅線要擋的事。
  次要用途是弱點掃描：它的結果取決於外部資料庫而非程式碼，同一份 commit
  過幾週可能就不同。原本**不設 inputs**（沒有需要參數化的分歧）；2026-11-02 有了
  「在分支上試跑打包」的需求，新增 `test_package`，見下方「半自動發行」。concurrency 沿用 `github.ref`，
  手動觸發會取消同分支進行中的 push 執行；「只留最新結果」通常正是想要的，
  真要分開再把 `github.event_name` 加進 group。
- **為什麼 PR 不設 paths-ignore（2026-09-01 定案）**：必過檢查等的是「檢查結果」，
  被 paths-ignore 跳過的 workflow 不會產生結果，純 .md 的 PR 會永遠 pending
  合不了。public repo 的 Actions 免費，用一兩分鐘建置換 Branch protection
  可以放心開必過檢查。push 端的 paths-ignore 保留。
- **為什麼 package job 用 matrix 產雙架構（2026-09-01 定案）**：映像綁 CPU 架構，
  amd64 給 x86_64 機器、arm64 給部署目標 Apple Silicon；
  單一架構的成品必有一邊只能靠模擬跑（不接受，見 §4 macOS 節）。

分支命名：`feature/` `fix/` `refactor/` `docs/` `chore/` `hotfix/`
＋ `YYYYMMDD-描述`，與 Conventional Commits 的 type 對齊。

本機防線：`.githooks/pre-push` 於推送前跑 CI 的核心子集（workflow 靜態檢查、後端測試、待產生 Migration 檢查＋前端
ESLint、Prettier 與型別檢查；Docker 建置留給雲端）。前端檢查在 `node_modules` 不存在時略過；存在卻沒有 ESLint（導入前裝的套件）時擋下，
提示先 `npm install`——略過的話，「hook 有跑」會被誤以為「前端檢查過了」。main 的必過檢查會擋住紅燈的 merge（見下方
Branch protection），hook 的作用是把紅燈提早到推送前發現，省一輪 CI 等待。每台機器需 `git config core.hooksPath .githooks`
啟用（未設定時靜默不觸發）；跳過用 `git push --no-verify`。
hook 測的是工作目錄、不是要推送的 commit，有未提交的修改時只印警告（2026-11-12）：擋下的話，「先推上去給別人看」也要 `--no-verify`。
hook 檔以 `.gitattributes` 強制 LF——CRLF 會讓 Git for Windows 的 sh 無法執行。

### Branch protection（2026-09-02 啟用）

以 GitHub ruleset「Protect main」實施：禁止刪除與 force push、所有改動經
Pull Request（核准數 0、討論串須全部 resolve）、merge 方式只允許 Squash、
必過檢查為 CI 的三個 job 且分支須與 main 同步。

- **核准數設 0**：單人維護，要求核准只會卡住自己；把關交給必過檢查。
- **分支須與 main 同步**：保證「CI 測過的程式碼」就是「merge 進 main 的程式碼」。
  代價是同時開著多個 Pull Request 時，每 merge 一個，其他的都要 Update branch
  再跑一輪 CI——單人專案很少同時開多個，接受。
- **改 CI job 名稱要同步改 ruleset**：必過檢查以 job 名稱比對，改名後會永遠等不到結果。

### Merge 策略：Squash merge（2026-10-30 定案）

#1–#5 用一般 merge，其中 4 個分支只有 1 個 commit，merge commit 沒有保留任何
額外資訊，只讓 commit 數翻倍、`git log` 難讀。改為每個 Pull Request 在 main 上
只留一個 commit；repo 設定與 ruleset 都只允許 Squash。

- **Pull Request title 即 main 上的 commit 標題**：必須是 Conventional Commits，
  type 英文、描述繁體中文。Squash 時 Commit message 欄位保持預設
  （`<title> (#N)`），不要手動改——main 禁止 force push，寫錯就無法修正。
- **Squash 的 Extended description 用純文字**：它會成為 commit 內文；`##` 開頭的行
  在 git 裡是註解，日後 amend／rebase 時會被刪掉，`git log` 也不渲染 Markdown。
  Pull Request 頁面上的 description 照範本用 Markdown，「驗證」不進 commit。
- **內容不寫只有當下才懂的指涉**（「參考專案」「上一則」），直接寫改了什麼、為什麼。
- **Dependabot**：title 是英文且由機器人產生，Squash 時例外地把 Commit message 改成
  中文（`chore(deps): 升級 <套件> <舊> → <新>（安全性修補）(#N)`），內文換成一兩行說明。
  未設 `dependabot.yml`——只收安全性更新，維持低噪音。
- **分支同步用 merge 不用 rebase**：推送過的分支 rebase 要 force push；
  同步用的 merge commit 會在 Squash 時消失。

放棄的東西：main 上看不到分支內逐個 commit 的歷史（仍保留在 Pull Request 頁面）；
Squash 後本機 `git branch -d` 認不出已合併，要確認無差異後改用 `-D`。
#6（中文標題慣例之前）、#10（Squash 時誤改 Commit message）與 #38（`Refactor/20261112 result error types`，沒有 type 前綴、也不是中文）的標題不符慣例，
依「不改動歷史」保留原樣。

### 開發流程與提交順序（2026-11-11 定案）

流程寫成 `.claude/skills/feature-flow`：業務需求 → 模組分類 → 實作 → 驗證 → 提交，中間有四個要使用者回覆才能過的關卡
（待決定事項都有答案、同意套用 diff、驗證確認無誤、同意推送）。

- **一支 Pull Request 內依「後端 → 前端 → 文件」分段 commit**：Pull Request 的 Commits 分頁可以逐層審查；
  Squash 後 main 上仍然只有一個 commit，分段不影響 main 的歷史。
- **測試跟著程式碼同一段**：另開「測試」commit 的話，前一個 commit 就是沒有測試的程式碼。
- **驗證分兩輪，都在 commit 之前**（2026-11-11 起，取代原本的「測試由使用者執行，不代跑」）：
  AI 先跑單元測試、API 與畫面檢查，會失敗的版本不會交到使用者手上，省下來回的時間；
  使用者再跑一輪才算驗收，因為 AI 的執行環境不一定和使用者相同（PowerShell 版本、瀏覽器、登入狀態）。
  發現的問題直接修在工作目錄，不會多出修正用的 commit。
- **中間的 commit 不保證能單獨運作**：例如後端改了回傳格式、前端還沒跟上。這種狀態不會進 main，
  CI 也只跑最新的 commit（concurrency），接受。
- **推送前可以整理 commit，推送後不整理**：本機的 commit 改寫不影響別人，修正前面那段的 commit 就用
  `--fixup` 加 `rebase --autosquash` 併回去，讓每段維持一個 commit；推送後改寫要 force push，
  而 Squash 後 main 上只留一個 commit，多幾個 commit 只影響 Pull Request 的 Commits 分頁，不值得冒覆蓋遠端的風險。

放棄的東西：推送後不改寫歷史，審查後的修正只能接在後面，分段順序只保證第一次推送時成立。

### 半自動發行（2026-11-02 定案）

**CI 產出並驗證成品，部署由人執行**。流程見 `docs/release.md`、部署見 `docs/deployment.md`。
不做自動部署（見下方「明確不做」）；日後若交給 MCP／agent 部署，照部署手冊的步驟執行。

- **版號從 `v0.1.0` 開始**：`0.x` 表示還在發展、不保證相容，符合「不正式上線」的定位；`1.0.0` 留給真的上線。
- **標籤必須在 main 上**：`.github/scripts/release-info.sh` 檢查，從功能分支打的標籤不產出任何成品。
  版號格式也在這裡擋（trigger 只看 `v` 開頭，`v1.2`、`vABC` 也會觸發）。
- **測試打包**（`workflow_dispatch` 的 `test_package`）：在任何分支跑完整打包與冒煙測試，版號 `0.0.0-test.<編號>`。
  為了「合併前先試跑」而在分支上打 `v*` 標籤是更糟的選項——已推送的標籤原則上不刪，會跟正式版號混在一起。
- **冒煙測試驗證的是成品，不是原始碼**：用剛建好的映像跑 `docker-compose.prod.yml`（`--no-build`），
  確認 api、postgres、mailpit 健康、client 執行中（nginx 未設 healthcheck）、首頁與 `/api` 反代可用、版號正確、種子資料存在。兩種架構各跑一次（各自是不同的映像）。
- **成品放 Release 草稿**：Actions artifact 30 天就刪，Release 附件不會過期；「草稿」就是半自動的人工確認點，
  人看過內容才 Publish。重跑同一個標籤時 Release 已存在則略過，不覆蓋。
- **版號寫進成品**：後端組件的 InformationalVersion（`GET /api/version`）與前端的 `version.json`，
  部署後才能確認「跑的是哪一版」。`/api/version` 不需登入：只含版號與 commit，冒煙測試也靠它核對。
- **prod compose 的映像標籤＝版號**（`APP_VERSION`）：部署是 `docker load` + `up --no-build`，
  回到上一版就是把 `APP_VERSION` 改回去。
- **CHANGELOG 發行時一次整理**：Squash 後 main 一個 commit 就是一個 Pull Request，
  `git log --first-parent` 就是草稿；平時不寫，避免 `[未發行]` 變成每次合併都衝突的熱點。

放棄的東西：沒有 registry，成品靠下載 `.tar.gz` 再 `docker load`（每次部署要搬幾百 MB）；
打包建置多了冒煙測試與 Release，從打標籤到草稿約 10–15 分鐘。

**尚未實施、留待條件成立**：

| 項目 | 觸發條件 |
|---|---|
| ~~Branch protection（main 禁直推、Pull Request 必須綠燈）~~ | 已實施（2026-09-02）：ruleset「Protect main」，見上方 Branch protection 節 |
| 測試覆蓋擴充（handler 單元測試、Testcontainers 整合測試、前端 Vitest） | 主要擴充方向——目前 CI 綠燈只證明「編得過」，證明不了「行為對」。**handler 單元測試隨各模組 CRUD 一起寫，依模組類型決定測試種類**（2026-11-03 定案）。覆蓋率（coverlet＋ReportGenerator 寫進 Summary，只顯示不設門檻）等整合測試與 Vitest 有內容後再加，只有單元測試時數字沒有參考價值 |
| ~~EnsureCreated → EF Migrations~~ | 已實施（2026-11-09）：API 啟動時套用 Migrations，見 §3 |
| ~~Repository 全面導入（2026-09-01 定案，見 §2）~~ | 已實施（2026-09-01）：4 個 feature Repository＋IUnitOfWork（交易由 Handler 統一提交），11 個 handler 全數改造 |
| ~~列表查詢分頁（docs/api-conventions.md「分頁」格式）~~ | 已實施（2026-11-09）：商品、搜尋、訂單列表；代碼表資料量固定不分頁，相關商品固定最多 8 筆。頁碼放網址（與分類、關鍵字一致），API 回傳格式改變，前後端同一個 Pull Request 上線 |
| ~~稽核欄位 CreatedOn/CreatedBy/ModifiedOn/ModifiedBy/Status（Status 兼軟刪除）~~ | 已實施（2026-11-09）：`AuditableEntity`＋`AuditInterceptor`，見 §3 |
| ~~庫存欄位與扣庫存交易~~ | 已實施（2026-11-18）：`products.stock`＋檢查約束，下單以條件式 UPDATE 扣庫存、和建立訂單同一個交易，庫存不足回 409；前端顯示售完與剩餘件數。理由見 §3「扣庫存用條件式 UPDATE」，業務規則見 `docs/modules/decisions/Orders.md` DD-ORD-002 |
| ~~CI 強化（build 步驟 pipefail、觸發分支補 refactor/docs/chore、v* 成品 amd64+arm64 matrix）~~ | 已實施（2026-09-01）：另含 PR 移除 paths-ignore、前端 npm audit（僅提醒）、測試失敗上傳 trx 報告 |
| ~~「先查再寫」的唯一索引競態改回友善 400（Register 重複 email 等）~~ | 已實施（2026-11-06）：`UnitOfWork` 把唯一索引違反翻譯成 `UniqueConstraintViolationException`，Handler 接住後回欄位錯誤；目前只有 `users.email` 一個唯一索引 |
| ~~套件弱點掃描改 `on: schedule` 定期執行~~ | 已實施（2026-12-14）：`vulnerability-scan.yml` 每週一掃描，有弱點就讓 job 失敗，由 GitHub 內建通知寄信（收信設定見 README「每週套件弱點掃描」）。起因是 `Microsoft.Bcl.Cryptography` 的弱點（#60）：NuGet 間接依賴沒有 Dependabot Pull Request，只有 CI 印出警告。所以 NuGet 任何等級都失敗，npm 只有 High 以上才失敗，其餘交給 Dependabot。`ci.yml` 的掃描維持只提醒：新弱點和當下的 Pull Request 無關，不該擋住合併。不接 SMTP：不必多管一組機密。放棄的東西：沒有忽略清單，等上游修正期間每週都會寄信；公開 repo 60 天沒有活動時排程會自動停用，要手動重新啟用 |
| ~~`v*` 標籤產出部署成品~~ | 已實施（2026-08-31）：package job 於 `v*` 標籤建映像、`docker save` 上傳 artifact。警告統計與套件弱點掃描亦已加入（`::warning` 註解 + Step Summary，僅提醒不阻擋）。2026-11-02 擴充為半自動發行（見上方） |
| DDD 分層拆成多專案（Domain／Application／Infrastructure／Api，同一個 `.slnx`；測試專案對應拆分） | 出現兩種以上的狀態轉換，而且有不同的操作者時（例：會員取消、後台出貨）（2026-11-19 改寫）。現在不拆的理由見 §2「為什麼是單一專案」；feature 切片讓搬遷是機械性工作（2026-11-03 記錄）。2026-11-18 導入扣庫存時評估：規則只有一個條件式 UPDATE，判斷依據還不夠。2026-11-19 導入訂單狀態時評估：只有「處理中 → 已取消」一種轉換，判斷必須寫在條件式 UPDATE 的 Where 才擋得住同時取消，放進 Entity 方法會有兩份規則；搬資料夾也會和進行中的分支衝突，要拆時獨立一支 `refactor` Pull Request（見 `docs/modules/decisions/Orders.md` DD-ORD-003） |
| Endpoint 改經 ISender ＋ pipeline behavior（理由與前置工作見 §2「為什麼 Endpoint 直接注入 handler」） | 出現第一個要套用到所有用例的橫切需求（例：稽核欄位導入後記錄操作者），且 endpoint filter 不夠用。會改到全部 Endpoints 檔，不與分頁、長度驗證等同批檔案的分支並行（2026-11-04 記錄）。前置工作完成一半（2026-11-12）：Result 已收斂成泛型；command 帶出結果型別的 `ICommand<TResult>` 尚未做 |
| ~~輸入長度驗證：超過資料庫欄位長度的輸入目前回 500~~ | 已實施（2026-11-06）：註冊與下單的 Handler 檢查長度、回欄位錯誤；上限定義成 Entity 常數，`HasMaxLength` 與 Handler 共用同一來源 |
| ~~下單數量上限：沒有上限時單價 × 數量可能溢位，算出錯誤的訂單金額~~ | 已實施（2026-11-06）：每項商品最多 99 件（`OrderItem.MaxQuantity`），同商品分多筆時看合計；前端購物車同步限制 |
| ~~OpenAPI 整數欄位顯示為 `integer`（Web 預設 `AllowReadingFromString` 讓它顯示成 integer/string）~~ | 已實施（2026-11-05）：`NumberHandling = Strict`，執行時與文件都只收 JSON 數字；請求格式錯誤一律由 `GlobalExceptionHandler` 回 400（原本開發環境會變成 500） |
| ~~字串含 NUL 字元（`\u0000`）：PostgreSQL 的文字欄位不接受，推論會回 500（尚未重現）~~ | 已實施（2026-11-17）：重現確認註冊、登入、重寄驗證信、忘記密碼、下單與搜尋都回 500（`PostgresException` 22021）。JSON 請求的字串含 NUL 一律回 400「請求格式錯誤。」（`JsonNulGuard`，掛在 TypeInfoResolver 的 modifier；不用自訂 converter，OpenAPI 的字串型別才不會消失）；搜尋的查詢字串不經過 JSON，把 NUL 當成分隔字元、不回錯誤 |
| ~~密碼長度上限：目前只有下限~~ | 已實施（2026-11-10）：8–20 字元，需含大寫、小寫英文字母、數字與半形符號，不可有空白（`PasswordPolicy`），比照常見線上服務；註冊與改密碼共用，登入不檢查（舊帳號可能不符）。放棄的東西：NIST SP 800-63B 建議至少允許 64 字元、不規定字元種類，密碼管理工具產生的長密碼與密碼片語會被擋 |
| ~~JWT 只放必要識別資訊：目前多放了 `email`、`name` claim（前端沒有解 token，可直接移除）~~ | 已實施（2026-11-06）：token 只留 `sub`；JWT 只簽章不加密，內容任何人都讀得到 |
| refresh token（短效 access token ＋ 可撤銷的 refresh token） | 目前不導入（2026-11-06 評估）：不正式上線，8 小時重新登入可接受；導入要多資料表、旋轉與重用偵測、撤銷，以及前端的 401 重試與同時刷新處理。條件：想當練習題、要讓舊 token 能提早作廢（改密碼、重設密碼、登出），或定位改為正式上線。導入時不放 localStorage（效期長，XSS 的風險比現行 8 小時 token 大），要搭配旋轉或 `HttpOnly` cookie；前置工作是前端 401 統一處理 |
| ~~前端統一處理 401：頁面開著時 token 過期，畫面仍顯示已登入，也不會導回登入頁；`fetchMe` 遇到任何錯誤（含網路中斷、500）都會登出~~ | 已實施（2026-11-06）：axios 攔截器收到 401 時統一登出，`meta.requiresAuth` 的頁面才導回登入頁；`fetchMe` 只有 404 才自行登出，暫時性錯誤保留 token |
| ~~API 回應與 `docs/api-conventions.md` 的落差：下單 201 回整個 Result、400 帶 `null` 欄位、Location 指向尚無的 `GET /api/orders/{id}`~~ | 已實施：泛型 Result＋ProblemDetails（2026-11-12，見 §2「用例結果」）；訂單明細 `GET /api/orders/{id}`（2026-11-16，業務規則見 `docs/modules/decisions/Orders.md` DD-ORD-001） |
| 前端 feature 頁面遷移到 UI 規範（Element Plus 元件、el-row／el-col、`formatMoney`、四種畫面狀態） | 隨各模組 CRUD 改版；目前 App.vue、HomeView、Auth 的登入、註冊頁（2026-11-11）與訂單明細頁（2026-11-16）照規範（見 `docs/ui-guidelines.md`）。遷移時一併處理（2026-11-12 全站掃描）：商品、搜尋列表的錯誤與空資料狀態；~~加入購物車的回饋，明細頁數量輸入用 min／max 限制，不默默截斷~~（已實施（2026-11-18）：`useAddToCart` 提示結果，明細頁改用 `el-input-number`，上限是庫存與 99 取小的）；結帳頁縣市／行政區載入失敗的處理、快速切換縣市時舊回應蓋掉新選項、~~送出成功的回饋~~（已實施（2026-11-16）：提示「訂單已送出」並導向明細頁）；header 搜尋列改用 Element Plus 並達 44px、搜尋頁不重複放搜尋框；header 的「我的訂單」與「登入／登出」統一依同一個狀態顯示；~~訂單時間轉 Asia/Taipei 顯示~~（已實施（2026-11-16）：`shared/utils/formatDateTime.ts`，列表與明細共用） |
| ~~Email 驗證（可延伸到忘記密碼）~~ | 已實施（2026-11-12）：註冊後寄驗證信，未完成驗證的帳號登入回 403；寄信用 MailKit，抽成 `Common/Email` 的 `IEmailSender`（之後與忘記密碼共用），寄信設定在啟動時檢查（`EmailOptions`、`AppOptions`）。token 效期 24 小時、只存 SHA-256 雜湊值，重寄冷卻 60 秒，既有帳號視為已驗證；業務規則與理由見 `docs/modules/decisions/Auth.md` DD-AUT-001，設定鍵見 `docs/configuration.md`。忘記密碼見下一列 |
| ~~忘記密碼~~ | 已實施（2026-11-16）：申請 `POST /api/auth/password-reset-emails`、重設 `POST /api/auth/password-resets`；token 另開 `password_reset_tokens`，效期 30 分鐘、只能用一次，產生與雜湊抽成和 Email 驗證共用的 `SecureToken`。回應一致（帳號不存在、冷卻 60 秒內都回 204），畫面列出剛送出的 Email 讓使用者自己核對；重設後不自動登入、寄通知信，已發出的 JWT 不作廢（見上方 refresh token）。業務規則與理由見 `docs/modules/decisions/Auth.md` DD-AUT-002 |
| ~~圖形驗證碼~~ | 已實施（2026-11-18）：只保護登入（開工時使用者決定，原本計畫先保護會寄信的端點）。SkiaSharp 自己產生圖片，字形用線段自己畫、不嵌入字型；答案存在記憶體，2 分鐘內有效、只能送出一次；檢查放 `CaptchaEndpointFilter`（§2 提到的 endpoint filter 的第一個使用者）。開發環境的固定答案 `KONBI`（`Captcha:DevelopmentAnswer`，其他環境設了就啟動失敗）。映像只帶目標架構的原生檔（§4）。業務規則與理由見 `docs/modules/decisions/Auth.md` DD-AUT-003。註冊、重寄驗證信、忘記密碼仍然沒有驗證碼，要加時端點加 `.RequireCaptcha()`、畫面加 `CaptchaInput` |
| ~~角色與後台權限~~ | 已實施（2026-11-20）：`users.role`（顧客、管理員）、`Admin` policy 每次查資料庫、`ADMIN_EMAIL` 在啟動時設定第一個管理員、`/admin` 後台版面與唯讀的商品與庫存一覽（`GET /api/admin/products`）。理由見 §5「角色與後台權限」，業務規則見 `docs/modules/decisions/Auth.md` DD-AUT-004 |
| ~~後台：補庫存與上下架~~ | 已實施（2026-11-25）：`POST /api/admin/products/{id}/stock-adjustments` 以增減量加條件式 UPDATE 調整（調整後 0–999，取消訂單歸還不受限）；`PUT`／`DELETE /api/admin/products/{id}/listing` 上下架，`products.is_listed` 和軟刪除分開，用具名 query filter；下單遇到已下架或已刪除的商品回 409「下列商品已停售：品名」；有下架後不提供刪除商品。庫存異動不另外記錄，只靠 `modified_on`／`modified_by`。業務規則見 `docs/modules/decisions/Products.md` DD-PRD-001。不做改價、改名 |
| 後台：出貨與完成 | 接在角色與後台權限之後（2026-11-19 記錄）。狀態：Pending 1、Shipped 3、Completed 5、Cancelled 9；出貨、完成只有管理員，取消是本人或管理員，已出貨不能取消。管理員取消走 `/api/admin/orders/{id}/cancel`，前台路由的擁有權檢查不加「或是管理員」；`TryCancelAsync` 綁定 userId，要另一條路徑；`OrderErrors.AlreadyCancelled` 改成依狀態回不同訊息。這一支會符合「DDD 分層拆成多專案」的觸發條件，先決定拆分要在它之前還是之後 |
| 第三方登入（Google、LINE） | 練習題（2026-11-11 記錄）；接在 Email 驗證之後：「同一個 Email 已用密碼註冊過」的帳號合併，要先確認 Email 屬於本人。後端要有 OAuth callback 端點、`users` 加提供者與外部 ID 欄位（Migration）；按鈕必須用 Google 與 LINE 官方的素材與配色。先決定提供者、帳號合併規則、只用第三方登入的帳號要不要能設定密碼 |
| ~~前端 ESLint＋Prettier（門檻錯誤 0，CI 與 pre-push 同步）~~ | 已實施（2026-11-12）：`flat/recommended`＋typescript-eslint `recommended`＋Prettier，錯誤與警告 0，CI 與 pre-push 一起阻擋；前端檔案強制 LF。理由見上方「為什麼前端 ESLint＋Prettier 的門檻也是 0」。原本預期要開的 unplugin-auto-import `eslintrc` 選項，實測不需要 |
| ~~前端開發相依套件 minimatch 的弱點（GHSA-g3hv-75wg-m249）：ESLint 與 typescript-eslint 都還要求 minimatch 10，Dependabot 的安全性更新失敗（2026-11-13 記錄）~~ | 已實施（2026-12-14）：上游改為要求 minimatch 11 之後，Dependabot 自動開了 Pull Request（#52、#59），minimatch 升到 11.0.13。等上游、不用 `overrides` 強制升級的做法可行，之後同類的弱點比照處理 |
| E2E 測試（Playwright） | 練習題（2026-11-12 記錄）：接在 Testcontainers 整合測試與前端 Vitest 之後。CI 用 prod compose 起完整環境再跑（同冒煙測試），先涵蓋註冊 → 登入 → 加入購物車 → 下單這條主線。先決定測試資料怎麼準備、只在打包時跑還是每個 Pull Request 都跑 |
| ~~購物車價格與現價不同步：加入購物車時存的價格與名稱不會更新，商品改價或下架後，結帳頁顯示的金額與實際成立的訂單不同，使用者送出前看不到實際金額（2026-11-12 記錄）~~ | 已實施（2026-11-20）：購物車頁與結帳頁載入時以 `GET /api/products?ids=` 校正，價格改成現價並提示、數量降到庫存並提示，售完與已下架（含已刪除）的列標示出來、不算進金額，移除後才能結帳；結帳送出被拒（400／409 的 `items`）時重新校正。理由見 §5「購物車放前端」，業務規則見 `docs/modules/decisions/Cart.md` DD-CRT-001。結帳 400「下列商品不存在」仍列 Id，留給權限管理的下架（停售回 409） |
| ~~Email 格式前後端規則不同：前端 el-form 的 `type: 'email'` 比後端的 regex 嚴格，經 API 註冊的 `a@b.c` 這類帳號在登入頁送不出去（2026-11-12 記錄）~~ | 已實施（2026-11-17）：登入頁只檢查必填（同「登入不檢查密碼規則」的理由）；註冊、重寄驗證信、忘記密碼改用 `features/Auth/constants/emailFormat.ts`，複製後端 `User.IsValidEmailFormat` 的規則，前後端接受的 Email 相同。放棄的東西：規則有兩份，改的時候兩邊一起改（同密碼規則） |
| 縣市／行政區只有示範資料：`DataSeeder` 只有台北市、新北市、高雄市各 2 區（2026-11-12 記錄） | 結帳頁遷移到 UI 規範時，或要讓別人試用時；先決定資料來源，匯入要走 Migration 或種子資料更新 |
| `orders.user_id`、`districts.city_code` 只存 Id、沒有外鍵，原因沒有記錄（2026-11-18 記錄，`LooseReferenceTests` 標「待確認」） | 決定要建外鍵，或寫下只存 Id 的原因。建外鍵時 Migration 會檢查既有資料，對不上的資料要先處理；改完更新允許清單並重新產生 `docs/database/`；不建外鍵的話，原因寫在該表檔案的「說明」 |
| 下單欄位的必填訊息是「請填寫…」，其他模組是「請輸入…」（2026-11-23 記錄） | 結帳頁遷移到 UI 規範、前端加上 rules 時一起改，前後端用同一種說法；`docs/api-conventions.md` 的範例一併改 |

**明確不做（專案不正式上線，2026-08-31 定案）**：
自動部署（registry + 環境核准）、登入速率限制、正式資料備份排程、
監控/日誌堆疊。這些防護的價值前提是「有真實使用者」；前提不成立，
做了就是空轉。若定位改變（真的要上線），此清單即是上線前檢查表。

---

## 7. 相關文件

| 文件 | 內容 |
|---|---|
| `README.md` | 專案結構、開發流程（The Feature Flow）、Docker、測試 |
| `.env.example` | compose 所需的環境變數清單 |
| `docker-compose.yml` | 開發環境 base（api + postgres + mailpit，與 override 合併；本機執行 API 時用 `up -d postgres mailpit`） |
| `docker-compose.prod.yml` | 部署環境（client + api + postgres + mailpit） |
| `docker/postgres/init/` | postgres volume 首次初始化時執行的腳本（建立應用程式帳號與資料庫） |
| `docs/api-conventions.md` | API 分層、路由、錯誤格式與驗證規範 |
| `docs/configuration.md` | 設定鍵一覽：用途、來源、是否機密、必填與格式限制 |
| `docs/database-design.md` | 資料表、欄位型別、共用欄位與 Migration 規範 |
| `docs/database/` | 每張資料表的說明、關聯與欄位（上半部自動產生，下半部「說明」手寫）；總表是 `README.md` |
| `docs/ui-guidelines.md` | 前端畫面、RWD 與中文排版規範 |
| `docs/modules/` | 各模組的業務規則、用例流程與業務決策紀錄（索引：`docs/modules/README.md`） |
| `docs/release.md` | 版號規則、發行步驟、測試打包 |
| `docs/deployment.md` | 部署手冊：載入映像、啟動、檢查、升級與回到上一版 |
| `CHANGELOG.md` | 變更紀錄（發行時整理） |
| `.github/pull_request_template.md` | Pull Request description 範本 |
| `.claude/skills/` | Claude Code 專案技能：`feature-flow`（需求到提交的開發流程）、`create-pr`（送審準備）、`review-pr`（審查清單）、`dev-env`（本機環境診斷） |
