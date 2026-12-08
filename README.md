# Mini Sportsbook — 迷你運動彩券投注與結算系統

一個針對**運動彩券／高併發帳務場景**設計的現代全端實戰專案，完整實作賽事盤口、投注下單、冪等防重、樂觀鎖防併發超扣、控盤封盤、開獎批次派彩與原生 SQL 損益報表。

## 技術棧 (Tech Stack)

| 層級 | 技術選型 | 實作重點 |
| :--- | :--- | :--- |
| **後端** | **C# / ASP.NET Core 8 Web API** | RESTful API、Scoped DI 分層架構、全域例外與耗時追蹤 Middleware、Swagger (OpenAPI)、CORS |
| **資料存取** | **EF Core 8 + Dapper** | 交易寫入採 EF Core（ACID Transaction、`RowVersion` 樂觀鎖、複合索引）；統計報表採 Dapper 原生 T-SQL |
| **資料庫** | **MSSQL (SQL Server 2022)** | `DECIMAL(18,2)` 金額精度、`rowversion` 樂觀鎖、Unique Index 冪等鍵、複合索引 `IX_Bets_MatchId_Status` |
| **前端** | **Vue 3 + HTML5 + CSS + JavaScript** | Composition API (`ref` / `computed` / `onMounted`)、父子元件 `props`/`emit`、Pinia 全域狀態、Axios 封裝 |
| **部署與容器化** | **Docker Compose + Nginx** | Multi-stage Dockerfile、Nginx 靜態託管與 `/api/*` 反向代理，一行指令啟動全套服務 |

---

## 系統架構 (Architecture)

```mermaid
flowchart LR
    Browser["使用者瀏覽器"] -->|"HTTP :8080"| Nginx["Nginx (Vue 3 靜態檔 + 反向代理)"]
    Nginx -->|"/"| Static["Vue 3 + Pinia SPA"]
    Nginx -->|"/api/*"| API["ASP.NET Core 8 Web API (Kestrel :8080)"]
    API -->|"EF Core (交易/樂觀鎖)"| MSSQL["MSSQL (SQL Server 2022 :1433)"]
    API -->|"Dapper (原生 T-SQL 報表)"| MSSQL
```

---

## 核心運彩工程設計亮點

1. **防併發超扣（Optimistic Concurrency + ACID Transaction）**
   - `Users` 資料表內建 SQL Server `rowversion` (`[Timestamp]`)。
   - 下注交易（`POST /api/bets`）在 `BeginTransactionAsync()` 內完成「封盤檢查 → 餘額檢查 → 扣款 → 寫入注單」。若高併發下同帳號餘額遭其他交易修改，EF Core 會在 `UPDATE` 階段偵測 `RowVersion` 不符並拋出 `DbUpdateConcurrencyException`，交易自動回滾並由 Middleware 回傳 `409 Conflict`。
2. **防重複下注（Idempotency Key）**
   - 前端送出下注時產生 UUID `IdempotencyKey`；資料庫在 `Bets.IdempotencyKey` 建立 **Unique Index**。網路重試或誤連點時，後端直接回傳原注單，確保絕不重複扣款。
3. **金融級金額精度**
   - C# 全面使用 `decimal`，MSSQL 採用 `DECIMAL(18,2)` 與 `DECIMAL(6,2)`，杜絕 `float/double` 二進位浮點誤差。
4. **EF Core 與 Dapper 混合策略**
   - 核心寫入交易使用 **EF Core** 享有強型別、Change Tracking 與樂觀鎖支援；唯讀查詢加上 `.AsNoTracking()` 與 `.Include()` 避開 N+1 Query。
   - 熱門賽事損益統計（`GET /api/reports/hot-matches`）使用 **Dapper** 執行原生 T-SQL `LEFT JOIN` / `GROUP BY`，兼顧開發效率與查詢效能。

---

## 快速啟動 (Quick Start)

### 方式一：Docker Compose 一鍵啟動（推薦，免裝 .NET / Node.js）

```bash
docker compose up --build -d
```

啟動完成後即可瀏覽：
- **運彩前端網頁 (Nginx + Vue 3)**：http://localhost:8080
- **後端 Swagger API 文件**：http://localhost:5050/swagger

### 方式二：本機開發模式 (Dev Mode)

```bash
# 1. 啟動 MSSQL 容器
docker compose up -d mssql

# 2. 啟動後端 ASP.NET Core Web API (Port 5050)
cd backend
dotnet run --urls http://localhost:5050

# 3. 啟動前端 Vue 3 (Port 5173)
cd ../frontend
npm install
npm run dev
```

---

## API 端點一覽

| Method | Endpoint | 說明 |
| :--- | :--- | :--- |
| `GET` | `/api/matches` | 查詢所有賽事與即時賠率 |
| `GET` | `/api/users/{id}` | 查詢會員資訊與帳戶餘額 |
| `POST` | `/api/users/{id}/topup` | 模擬儲值 |
| `POST` | `/api/bets` | 下注（含冪等鍵、交易與樂觀鎖） |
| `GET` | `/api/bets?userId=1` | 查詢會員歷史注單 |
| `PUT` | `/api/admin/matches/{id}/odds` | 控盤：更新賠率或切換 `Open / Locked` 封盤 |
| `POST` | `/api/admin/matches/{id}/settle` | 控盤：開獎並批次派彩 |
| `GET` | `/api/reports/hot-matches` | 熱門賽事投注與莊家淨損益報表（Dapper 原生 SQL） |

---

## Azure / AWS 雲端部署對應架構

本專案已完成容器化（Multi-stage Dockerfile），可直接對應至主流雲端託管服務：

| 元件 | 本機 Docker Compose | Microsoft Azure | AWS |
| :--- | :--- | :--- | :--- |
| **前端靜態資源** | Nginx Container (`frontend`) | Azure Static Web Apps / Blob + CDN | S3 + CloudFront |
| **後端 Web API** | ASP.NET Core Container (`backend`) | Azure App Service / Container Apps / AKS | AWS ECS (Fargate) / EKS |
| **關聯式資料庫** | SQL Server 2022 Container (`mssql`) | Azure SQL Database | Amazon RDS for SQL Server |
| **機密與連線管理** | `.env` 環境變數 | Azure Key Vault | AWS Secrets Manager |
