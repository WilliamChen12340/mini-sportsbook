<script setup>
import { reactive, watch } from 'vue'
import { useSportsbookStore } from '../stores/sportsbookStore'

const store = useSportsbookStore()
const drafts = reactive({})

// Sync local editable drafts whenever matches update
watch(
  () => store.matches,
  (list) => {
    for (const m of list) {
      drafts[m.id] = {
        homeOdds: m.homeOdds,
        drawOdds: m.drawOdds,
        awayOdds: m.awayOdds,
        status: m.status
      }
    }
  },
  { immediate: true }
)

function saveOdds(matchId) {
  const d = drafts[matchId]
  store.updateMatchOdds(matchId, {
    homeOdds: Number(d.homeOdds),
    drawOdds: Number(d.drawOdds),
    awayOdds: Number(d.awayOdds),
    status: d.status
  })
}
</script>

<template>
  <div class="admin-layout">
    <div v-if="store.authRole !== 'Trader'" class="panel rbac-lock-panel">
      <div class="demo-rbac-banner">
        <strong>403 Forbidden — RBAC Protected Area</strong><br />
        Currently authenticated as <code>{{ store.authUsername }}</code> (JWT Role: <code>{{ store.authRole }}</code>).
        All <code>/api/admin/*</code> and <code>/api/reports/*</code> endpoints enforce
        <code>[Authorize(Roles = "Trader,Admin")]</code> on the ASP.NET Core backend.
      </div>
      <div class="rbac-actions">
        <button class="submit-btn" :disabled="store.isSwitchingRole" @click="store.switchRole('Trader')">
          Switch to Trader JWT (Unlock Console)
        </button>
        <button class="secondary-btn" @click="store.testForbiddenAsPlayer()">
          Test 403 Forbidden API Call
        </button>
      </div>
    </div>

    <template v-else>
      <div class="demo-rbac-banner authorized">
        <strong>Authenticated as {{ store.authUsername }} (JWT Role: {{ store.authRole }})</strong> —
        Authorized via <code>Authorization: Bearer &lt;JWT&gt;</code> &amp;
        <code>[Authorize(Roles = "Trader,Admin")]</code>.
      </div>

      <section class="panel">
      <div class="panel-header">
        <h2>Trader Console (Odds / Lock Market / Settle)</h2>
        <button class="secondary-btn" @click="store.resetDemo()">Reset Demo Data</button>
      </div>

      <div class="admin-list">
        <div v-for="match in store.matches" :key="match.id" class="admin-card">
          <div class="admin-title">
            <span class="league-badge">{{ match.league }}</span>
            <strong>{{ match.homeTeam }} vs {{ match.awayTeam }}</strong>
            <span class="status-pill" :class="match.status.toLowerCase()">{{ match.status }}</span>
          </div>

          <div v-if="match.status !== 'Settled' && drafts[match.id]" class="admin-controls">
            <label>
              Home Odds
              <input v-model.number="drafts[match.id].homeOdds" type="number" step="0.05" min="1.01" />
            </label>
            <label v-if="match.drawOdds > 0">
              Draw Odds
              <input v-model.number="drafts[match.id].drawOdds" type="number" step="0.05" min="1.01" />
            </label>
            <label>
              Away Odds
              <input v-model.number="drafts[match.id].awayOdds" type="number" step="0.05" min="1.01" />
            </label>
            <label>
              Status
              <select v-model="drafts[match.id].status">
                <option value="Open">Open</option>
                <option value="Locked">Locked</option>
              </select>
            </label>
            <button class="secondary-btn" @click="saveOdds(match.id)">Update Market</button>
          </div>

          <div v-if="match.status !== 'Settled'" class="settle-row">
            <span class="hint">Settle & Payout:</span>
            <button class="settle-btn" @click="store.settleMatch(match.id, 'Home')">Home ({{ match.homeTeam }})</button>
            <button v-if="match.drawOdds > 0" class="settle-btn" @click="store.settleMatch(match.id, 'Draw')">Draw</button>
            <button class="settle-btn" @click="store.settleMatch(match.id, 'Away')">Away ({{ match.awayTeam }})</button>
          </div>
          <div v-else class="hint">
            Settled · Result: <strong>{{ match.result }}</strong>
          </div>
        </div>
      </div>
    </section>

    <section class="panel">
      <div class="panel-header">
        <h2>Hot Matches P&amp;L Report (Dapper Raw T-SQL)</h2>
      </div>
      <table class="data-table">
        <thead>
          <tr>
            <th>League</th>
            <th>Match</th>
            <th>Status</th>
            <th>Total Bets</th>
            <th>Total Stake</th>
            <th>Total Payout</th>
            <th>House Net P&amp;L</th>
          </tr>
        </thead>
        <tbody>
          <tr v-for="row in store.reports" :key="row.matchId">
            <td>{{ row.league }}</td>
            <td>{{ row.matchTitle }}</td>
            <td>{{ row.status }}</td>
            <td>{{ row.totalBets }}</td>
            <td>${{ Number(row.totalStake).toLocaleString() }}</td>
            <td>${{ Number(row.totalPayout).toLocaleString() }}</td>
            <td :class="row.houseNetProfit >= 0 ? 'profit-pos' : 'profit-neg'">
              ${{ Number(row.houseNetProfit).toLocaleString() }}
            </td>
          </tr>
        </tbody>
      </table>
    </section>
    </template>
  </div>
</template>
