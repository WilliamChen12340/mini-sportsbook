# Mini Sportsbook — Full-Stack Sports Betting & Settlement System

A modern full-stack sportsbook application designed around **high-concurrency sports betting and ledger consistency**. It implements live match odds, bet placement, idempotency protection, optimistic concurrency control against overdrafts, trading/risk management controls (odds updates & market locking), atomic batch settlement, and raw T-SQL analytics reporting.

## Tech Stack

| Layer | Technology | Key Implementation Details |
| :--- | :--- | :--- |
| **Backend** | **C# / ASP.NET Core 8 Web API** | RESTful API, Scoped DI layered architecture, global exception & latency middleware, Swagger (OpenAPI), CORS |
| **Data Access** | **EF Core 8 + Dapper** | Hybrid strategy: EF Core for ACID transactions, `RowVersion` optimistic concurrency & indexes; Dapper for raw T-SQL analytics |
| **Database** | **MSSQL (SQL Server 2022)** | `DECIMAL(18,2)` financial precision, `rowversion` concurrency token, Unique Index idempotency key, composite index `IX_Bets_MatchId_Status` |
| **Frontend** | **Vue 3 + HTML5 + CSS + JavaScript** | Composition API (`ref` / `computed` / `onMounted`), `props`/`emit` component communication, Pinia state management, Axios client |
| **Deployment** | **Docker Compose + Nginx** | Multi-stage Dockerfiles, Nginx static SPA hosting & `/api/*` reverse proxy, one-command full-stack startup |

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
| `GET` | `/api/reports/hot-matches` | Hot matches betting volume & house P&L report (Dapper raw T-SQL) |

---

## Cloud Deployment Mapping (Azure / AWS)

With multi-stage Dockerfiles already configured, each component maps cleanly to managed cloud services:

| Component | Local Docker Compose | Microsoft Azure | AWS |
| :--- | :--- | :--- | :--- |
| **Frontend SPA** | Nginx Container (`frontend`) | Azure Static Web Apps / Blob + CDN | S3 + CloudFront |
| **Backend Web API** | ASP.NET Core Container (`backend`) | Azure App Service / Container Apps / AKS | AWS ECS (Fargate) / EKS |
| **Relational DB** | SQL Server 2022 Container (`mssql`) | Azure SQL Database | Amazon RDS for SQL Server |
| **Secrets & Config** | `.env` Environment Variables | Azure Key Vault | AWS Secrets Manager |
