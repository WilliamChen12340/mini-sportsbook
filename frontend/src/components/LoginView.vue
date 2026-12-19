<script setup>
import { ref } from 'vue'
import { useRouter } from 'vue-router'
import { useSportsbookStore } from '../stores/sportsbookStore'

const store = useSportsbookStore()
const router = useRouter()
const username = ref('DemoPlayer')
const password = ref('Player@123')
const errorMsg = ref('')

async function handleSubmit() {
  errorMsg.value = ''
  try {
    await store.loginWithCredentials(username.value, password.value)
    const isTrader = store.authRole === 'Trader' || store.authRole === 'Admin'
    await router.push(isTrader ? '/admin' : '/markets')
  } catch (err) {
    errorMsg.value = err.message || 'Sign in failed'
  }
}

async function quickLogin(u, p) {
  username.value = u
  password.value = p
  await handleSubmit()
}
</script>

<template>
  <div class="login-page">
    <div class="login-card">
      <div class="login-brand">
        <span class="logo-dot"></span>
        <div>
          <h1>Mini Sportsbook</h1>
          <small>ASP.NET Core · Azure SQL · Vue 3 · SignalR · JWT RBAC</small>
        </div>
      </div>

      <p class="login-subtitle">Sign in to access the sportsbook platform</p>

      <form class="login-form" @submit.prevent="handleSubmit">
        <label class="field-label" for="login-username">Username</label>
        <input
          id="login-username"
          v-model="username"
          type="text"
          class="stake-input"
          autocomplete="username"
          required
        />

        <label class="field-label" for="login-password">Password</label>
        <input
          id="login-password"
          v-model="password"
          type="password"
          class="stake-input"
          autocomplete="current-password"
          required
        />

        <p v-if="errorMsg" class="warn-text">{{ errorMsg }}</p>

        <button type="submit" class="submit-btn" :disabled="store.isLoggingIn">
          {{ store.isLoggingIn ? 'Signing in...' : 'Sign In' }}
        </button>
      </form>

      <div class="demo-accounts">
        <div class="demo-accounts-title">Demo Accounts (click to sign in)</div>
        <div class="demo-account-grid">
          <button
            type="button"
            class="demo-acct-btn"
            :disabled="store.isLoggingIn"
            @click="quickLogin('DemoPlayer', 'Player@123')"
          >
            <span class="role-tag player">Player</span>
            <strong>DemoPlayer</strong>
            <small>Markets &amp; Betting · Player@123</small>
          </button>

          <button
            type="button"
            class="demo-acct-btn trader"
            :disabled="store.isLoggingIn"
            @click="quickLogin('DemoTrader', 'Trader@123')"
          >
            <span class="role-tag admin">Trader</span>
            <strong>DemoTrader</strong>
            <small>Odds, Lock &amp; Settle · Trader@123</small>
          </button>
        </div>
      </div>
    </div>
  </div>
</template>
