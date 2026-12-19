<script setup>
import { ref, computed, watch, onMounted } from 'vue'
import { useSportsbookStore } from './stores/sportsbookStore'
import LoginView from './components/LoginView.vue'
import MatchList from './components/MatchList.vue'
import BetSlip from './components/BetSlip.vue'
import AdminPanel from './components/AdminPanel.vue'

const store = useSportsbookStore()
const activeTab = ref('betting') // 'betting' | 'history' | 'admin'
const isTrader = computed(() => store.authRole === 'Trader' || store.authRole === 'Admin')
const apiOrigin = (import.meta.env.VITE_API_BASE_URL || 'http://localhost:5050/api').replace(/\/api\/?$/, '')
const swaggerUrl = `${apiOrigin}/swagger`
const githubUrl = 'https://github.com/WilliamChen12340/mini-sportsbook'

// Default Traders directly to Trader Console, Players directly to Markets
watch(
  () => store.authRole,
  (role) => {
    if (role === 'Trader' || role === 'Admin') {
      activeTab.value = 'admin'
    } else if (role === 'Player') {
      activeTab.value = 'betting'
    }
  }
)

onMounted(async () => {
  if (store.restoreSession()) {
    await store.refreshAll()
    if (isTrader.value) {
      activeTab.value = 'admin'
      await store.refreshReports()
    }
    store.connectLiveUpdates()
  }
})
</script>

<template>
  <div class="app-shell">
    <div v-if="store.toast.show" class="toast" :class="store.toast.type">
      {{ store.toast.message }}
    </div>

    <LoginView v-if="!store.isAuthenticated" />

    <template v-else>
      <header class="topbar">
        <div class="brand">
          <span class="logo-dot"></span>
          <div>
            <h1>Mini Sportsbook</h1>
            <small>
              ASP.NET Core · Azure SQL · Vue 3 · SignalR
              <span v-if="store.isLiveConnected"> (Live)</span>
            </small>
          </div>
        </div>

        <nav class="tabs">
          <template v-if="!isTrader">
            <button :class="{ active: activeTab === 'betting' }" @click="activeTab = 'betting'">
              Markets
            </button>
            <button :class="{ active: activeTab === 'history' }" @click="activeTab = 'history'">
              My Bets ({{ store.bets.length }})
            </button>
          </template>
          <template v-else>
            <button
              :class="{ active: activeTab === 'admin' }"
              @click="activeTab = 'admin'; store.refreshReports()"
            >
              Trader Console &amp; Reports
            </button>
            <button :class="{ active: activeTab === 'betting' }" @click="activeTab = 'betting'">
              Live Markets View
            </button>
          </template>
        </nav>

        <div class="wallet">
          <div v-if="!isTrader">
            <span class="wallet-user">{{ store.authUsername }} · Player</span>
            <strong class="wallet-balance">${{ Number(store.user.balance).toLocaleString() }}</strong>
          </div>
          <div v-else>
            <span class="wallet-user">{{ store.authUsername }}</span>
            <span class="role-tag admin">Trader</span>
          </div>
          <button v-if="!isTrader" class="topup-btn" @click="store.topUp(1000)">+ $1,000</button>
          <button class="secondary-btn" @click="store.logout()">Sign Out</button>
        </div>
      </header>

      <main class="container">
        <!-- Tab 1: Live Markets + Bet Slip -->
        <div v-if="activeTab === 'betting'" class="betting-grid">
          <MatchList
            :matches="store.matches"
            :selected-bet="store.selectedBet"
            :loading="store.isLoading"
            @select-odds="store.selectOdds"
          />
          <BetSlip />
        </div>

        <!-- Tab 2: Bet History (Player) -->
        <section v-else-if="activeTab === 'history'" class="panel">
          <div class="panel-header">
            <h2>My Bet History</h2>
            <button class="secondary-btn" @click="store.refreshAll()">Refresh</button>
          </div>
          <div v-if="store.bets.length === 0" class="empty-slip">No bets placed yet</div>
          <table v-else class="data-table">
            <thead>
              <tr>
                <th>Ticket #</th>
                <th>Match</th>
                <th>Selection</th>
                <th>Locked Odds</th>
                <th>Stake</th>
                <th>Potential Payout</th>
                <th>Actual Payout</th>
                <th>Status</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="bet in store.bets" :key="bet.id">
                <td>#{{ bet.id }}</td>
                <td>{{ bet.matchTitle }}</td>
                <td>{{ bet.selection }}</td>
                <td>{{ Number(bet.lockedOdds).toFixed(2) }}</td>
                <td>${{ Number(bet.stake).toLocaleString() }}</td>
                <td>${{ Number(bet.potentialPayout).toLocaleString() }}</td>
                <td>${{ Number(bet.actualPayout).toLocaleString() }}</td>
                <td>
                  <span class="status-pill" :class="bet.status.toLowerCase()">{{ bet.status }}</span>
                </td>
              </tr>
            </tbody>
          </table>
        </section>

        <!-- Tab 3: Trader Console & Dapper Analytics Report (Trader/Admin only) -->
        <AdminPanel v-else />
      </main>
    </template>

    <footer class="app-footer">
      <span>Demo environment · Simulated odds</span>
      <span class="footer-sep">·</span>
      <a :href="swaggerUrl" target="_blank" rel="noopener noreferrer">API Docs (Swagger)</a>
      <span class="footer-sep">·</span>
      <a :href="githubUrl" target="_blank" rel="noopener noreferrer">GitHub</a>
    </footer>
  </div>
</template>
