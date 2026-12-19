<script setup>
import { ref } from 'vue'
import { useRouter } from 'vue-router'
import { useSportsbookStore } from '../stores/sportsbookStore'

const store = useSportsbookStore()
const router = useRouter()
const mode = ref('login') // 'login' | 'register'
const username = ref('DemoPlayer')
const password = ref('Player@123')
const confirmPassword = ref('')
const errorMsg = ref('')

function switchMode(nextMode) {
  mode.value = nextMode
  errorMsg.value = ''
  if (nextMode === 'register') {
    username.value = ''
    password.value = ''
    confirmPassword.value = ''
  } else {
    username.value = 'DemoPlayer'
    password.value = 'Player@123'
  }
}

async function handleSubmit() {
  errorMsg.value = ''
  try {
    if (mode.value === 'register') {
      if (password.value !== confirmPassword.value) {
        errorMsg.value = 'Passwords do not match.'
        return
      }
      await store.registerAccount(username.value, password.value)
      await router.push('/markets')
    } else {
      await store.loginWithCredentials(username.value, password.value)
      const isTrader = store.authRole === 'Trader' || store.authRole === 'Admin'
      await router.push(isTrader ? '/admin' : '/markets')
    }
  } catch (err) {
    errorMsg.value = err.message || (mode.value === 'register' ? 'Registration failed' : 'Sign in failed')
  }
}

async function quickLogin(u, p) {
  mode.value = 'login'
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

      <div class="auth-mode-tabs">
        <button
          type="button"
          class="auth-mode-btn"
          :class="{ active: mode === 'login' }"
          @click="switchMode('login')"
        >
          Sign In
        </button>
        <button
          type="button"
          class="auth-mode-btn"
          :class="{ active: mode === 'register' }"
          @click="switchMode('register')"
        >
          Create Account
        </button>
      </div>

      <p class="login-subtitle">
        {{
          mode === 'register'
            ? 'Register a new Player account ($10,000 demo balance, PBKDF2 hashed password)'
            : 'Sign in to access the sportsbook platform'
        }}
      </p>

      <form class="login-form" @submit.prevent="handleSubmit">
        <label class="field-label" for="login-username">Username</label>
        <input
          id="login-username"
          v-model="username"
          type="text"
          class="stake-input"
          minlength="3"
          maxlength="32"
          :placeholder="mode === 'register' ? '3–32 characters (e.g. player_01)' : ''"
          autocomplete="username"
          required
        />

        <label class="field-label" for="login-password">Password</label>
        <input
          id="login-password"
          v-model="password"
          type="password"
          class="stake-input"
          minlength="6"
          :placeholder="mode === 'register' ? 'At least 6 characters' : ''"
          :autocomplete="mode === 'register' ? 'new-password' : 'current-password'"
          required
        />

        <template v-if="mode === 'register'">
          <label class="field-label" for="login-confirm">Confirm Password</label>
          <input
            id="login-confirm"
            v-model="confirmPassword"
            type="password"
            class="stake-input"
            minlength="6"
            autocomplete="new-password"
            required
          />
        </template>

        <p v-if="errorMsg" class="warn-text">{{ errorMsg }}</p>

        <button type="submit" class="submit-btn" :disabled="store.isLoggingIn">
          {{
            store.isLoggingIn
              ? (mode === 'register' ? 'Creating Account...' : 'Signing in...')
              : (mode === 'register' ? 'Register as Player' : 'Sign In')
          }}
        </button>
      </form>

      <div class="demo-accounts">
        <div class="demo-accounts-title">Quick Demo Accounts (click to sign in)</div>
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
