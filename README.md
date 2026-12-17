# Mini Sportsbook — Full-Stack Sports Betting & Settlement System

- **Live Demo (Azure Static Web Apps)**: https://red-dune-0e15d3d00.6.azurestaticapps.net
- **Backend API Swagger (Docker on Azure Container Apps)**: https://mini-sportsbook-api-aca.nicebeach-ab23da05.japaneast.azurecontainerapps.io/swagger

A full-stack sportsbook application designed around **high-concurrency sports betting and ledger consistency**. It implements live match odds, bet placement, idempotency protection, optimistic concurrency control against overdrafts, trading/risk management controls (odds updates, market locking, demo reset), atomic batch settlement, and raw T-SQL analytics reporting.

## Tech Stack

| Layer | Technology | Key Implementation Details |
| :--- | :--- | :--- |
| **Backend** | **C# / ASP.NET Core (.NET 10 LTS)** | RESTful API, SignalR real-time hub, Scoped DI layered architecture, global exception & latency middleware, Swagger (OpenAPI), CORS, `/health` probe |
| **Data Access** | **EF Core + Dapper** | Hybrid strategy: EF Core for ACID transactions, `RowVersion` optimistic concurrency & indexes; Dapper for raw T-SQL analytics |
| **Database** | **MS SQL (Azure SQL / SQL Server 2022)** | `DECIMAL(18,2)` financial precision, `rowversion` concurrency token, Unique Index idempotency key, composite index `IX_Bets_MatchId_Status` |
| **Frontend** | **Vue 3 + HTML5 + CSS + JavaScript** | Composition API (`ref` / `computed` / `onMounted`), `props`/`emit`, Pinia state management, Axios client, SignalR live updates, 2-way (NBA) & 3-way (Football) markets |
| **Testing & CI/CD** | **xUnit + GitHub Actions** | Automated unit/integration tests (SQLite in-memory) covering balance deduction, idempotency, market lock, 2-way validation & settlement before every deploy |
| **Deployment** | **Docker + Microsoft Azure** | Backend Docker image pushed to GHCR & deployed on Azure Container Apps; Vue 3 on Azure Static Web Apps; Azure SQL; local Docker Compose |

---

## System Architecture

```mermaid
flowchart LR
    Browser["Web Browser"] -->|"HTTP :8080"| Nginx["Nginx (Vue 3 Static Files + Reverse Proxy)"]
    Nginx -->|"/"| Static["Vue 3 + Pinia SPA"]
    Nginx -->|"/api/*"| API["ASP.NET Core 8 Web API (Kestrel :8080)"]
    API -->|"EF Core (Transactions / Optimistic Lock)"| MSSQL["MSSQL (SQL Server 2022 :1433)"]
    API -->|"Dapper (Raw T-SQL Reports)"| MSSQL
```

---

## Core Engineering Highlights

1. **Overdraft Prevention via Optimistic Concurrency & ACID Transactions**
   - The `Users` table uses SQL Server's `rowversion` (`[Timestamp]`) column.
   - Bet placement (`POST /api/bets`) runs inside an explicit `BeginTransactionAsync()` block performing market status validation, balance verification, deduction, and bet insertion atomically. Under concurrent requests for the same account, EF Core validates `RowVersion` on `UPDATE` and throws `DbUpdateConcurrencyException`, automatically rolling back the transaction and returning `409 Conflict`.
2. **Duplicate Charge Prevention (Idempotency Key)**
   - The frontend attaches a UUID `IdempotencyKey` to each bet submission, enforced by a **Unique Index** on `Bets.IdempotencyKey`. Network retries or accidental double-clicks return the existing bet record without double-charging.
3. **Financial Precision**
   - Uses C# `decimal` and MSSQL `DECIMAL(18,2)` / `DECIMAL(6,2)` across all balances, stakes, odds, and payouts to eliminate binary floating-point (`float`/`double`) rounding errors.
4. **Hybrid EF Core + Dapper Strategy**
   - Transactional writes leverage **EF Core** for strong typing, change tracking, and optimistic concurrency, with `.AsNoTracking()` and `.Include()` optimizing read paths and preventing N+1 queries.
   - Hot-match volume and house P&L analytics (`GET /api/reports/hot-matches`) use **Dapper** with hand-tuned T-SQL (`LEFT JOIN` / `GROUP BY`) for minimal overhead.

---

## Quick Start

### Option 1: One-Command Docker Compose (Recommended)

```bash
docker compose up --build -d
```

Once running, open:
- **Sportsbook Web UI (Nginx + Vue 3)**: http://localhost:8080
- **Backend Swagger UI**: http://localhost:5050/swagger

### Option 2: Local Development Mode

```bash
# 1. Start MSSQL container
docker compose up -d mssql

# 2. Run ASP.NET Core Web API (Port 5050)
cd backend
dotnet run --urls http://localhost:5050

# 3. Run Vue 3 Dev Server (Port 5173)
cd ../frontend
npm install
npm run dev
```

---

## API Endpoints

| Method | Endpoint | Description |
| :--- | :--- | :--- |
| `GET` | `/api/matches` | List all matches and current odds |
| `GET` | `/api/users/{id}` | Get user profile and wallet balance |
| `POST` | `/api/users/{id}/topup` | Top up demo wallet balance |
| `POST` | `/api/bets` | Place a bet (idempotency + ACID transaction + optimistic lock) |
| `GET` | `/api/bets?userId=1` | List user's bet history |
| `PUT` | `/api/admin/matches/{id}/odds` | Trader console: update odds or toggle `Open` / `Locked` status |
| `POST` | `/api/admin/matches/{id}/settle` | Trader console: settle match and batch-credit winning payouts |
| `POST` | `/api/admin/reset-demo` | Trader console: reset demo bets, restore $10,000 balance, and reopen all matches |
| `GET` | `/api/reports/hot-matches` | Hot matches betting volume & house P&L report (Dapper raw T-SQL) |

---

## Cloud Deployment (Live on Microsoft Azure)

Deployed automatically via **GitHub Actions CI/CD** on push to `main`:

| Component | Local Docker Compose | Live Azure Deployment |
| :--- | :--- | :--- |
| **Frontend SPA** | Nginx Container (`frontend`) | **Azure Static Web Apps** (Vue 3 + SPA routing) |
| **Backend Web API** | ASP.NET Core Container (`backend`) | **Azure Container Apps** (Docker image via GHCR, `.NET 10 LTS`) |
| **Relational DB** | SQL Server 2022 Container (`mssql`) | **Azure SQL Database (Serverless)** with EF Core retry strategy |
