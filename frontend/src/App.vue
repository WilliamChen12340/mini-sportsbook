<script setup>
import { computed, onMounted } from 'vue'
import { useRouter, useRoute } from 'vue-router'
import { useSportsbookStore } from './stores/sportsbookStore'

const store = useSportsbookStore()
const router = useRouter()
const route = useRoute()
const isTrader = computed(() => store.authRole === 'Trader' || store.authRole === 'Admin')
const apiOrigin = (import.meta.env.VITE_API_BASE_URL || 'http://localhost:5050/api').replace(/\/api\/?$/, '')
const swaggerUrl = `${apiOrigin}/swagger`
const githubUrl = 'https://github.com/WilliamChen12340/mini-sportsbook'

function handleLogout() {
  store.logout()
  router.push('/login')
}

async function handleDeleteAccount() {
  const ok = window.confirm(
    `Delete account "${store.authUsername}"?\n\nThis will deactivate & anonymize your account (settled bet history is preserved for audit compliance). Accounts with unsettled pending bets cannot be deleted.`
  )
  if (!ok) return
  try {
    await store.deleteOwnAccount()
    await router.push('/login')
  } catch (err) {
    store.showToast(err.message, 'error')
  }
}

onMounted(async () => {
  if (store.isAuthenticated || store.restoreSession()) {
    await store.refreshAll()
    if (isTrader.value) {
      await store.refreshReports()
    }
  } else {
    await store.refreshMatches()
  }
  store.connectLiveUpdates()
})
</script>

<template>
  <div class="app-shell">
    <div v-if="store.toast.show" class="toast" :class="store.toast.type">
      {{ store.toast.message }}
    </div>

    <header v-if="route.name !== 'login'" class="topbar">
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
        <template v-if="!store.isAuthenticated">
          <RouterLink to="/markets" class="tab-link">Live Markets</RouterLink>
        </template>
        <template v-else-if="!isTrader">
          <RouterLink to="/markets" class="tab-link">Markets</RouterLink>
          <RouterLink to="/my-bets" class="tab-link">My Bets ({{ store.bets.length }})</RouterLink>
        </template>
        <template v-else>
          <RouterLink to="/admin" class="tab-link" @click="store.refreshReports()">
            Trader Console &amp; Reports
          </RouterLink>
          <RouterLink to="/markets" class="tab-link">Live Markets View</RouterLink>
        </template>
      </nav>

      <div class="wallet">
        <template v-if="!store.isAuthenticated">
          <RouterLink to="/login" class="topup-btn" style="text-decoration: none">Sign In / Demo</RouterLink>
        </template>
        <template v-else>
          <div v-if="!isTrader">
            <span class="wallet-user">{{ store.authUsername }} · Player</span>
            <strong class="wallet-balance">${{ Number(store.user.balance).toLocaleString() }}</strong>
          </div>
          <div v-else>
            <span class="wallet-user">{{ store.authUsername }}</span>
            <span class="role-tag admin">Trader</span>
          </div>
          <button v-if="!isTrader" class="topup-btn" @click="store.topUp(1000)">+ $1,000</button>
          <button
            v-if="!isTrader && store.authUsername !== 'DemoPlayer'"
            class="danger-btn"
            @click="handleDeleteAccount"
          >
            Delete Account
          </button>
          <button class="secondary-btn" @click="handleLogout">Sign Out</button>
        </template>
      </div>
    </header>

    <main :class="route.name === 'login' ? 'login-main' : 'container'">
      <RouterView />
    </main>

    <footer class="app-footer">
      <span>Demo environment · Simulated odds</span>
      <span class="footer-sep">·</span>
      <a :href="swaggerUrl" target="_blank" rel="noopener noreferrer">API Docs (Swagger)</a>
      <span class="footer-sep">·</span>
      <a :href="githubUrl" target="_blank" rel="noopener noreferrer">GitHub</a>
    </footer>
  </div>
</template>
