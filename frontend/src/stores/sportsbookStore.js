import { defineStore } from 'pinia'
import { ref } from 'vue'
import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr'
import { sportsbookApi, setAuthToken } from '../api/sportsbookApi'

/**
 * Pinia global store:
 * Shares wallet balance, match markets, bet history, and analytics reports across all components.
 */
export const useSportsbookStore = defineStore('sportsbook', () => {
  const user = ref({ id: 1, username: 'DemoPlayer', balance: 0 })
  const matches = ref([])
  const bets = ref([])
  const reports = ref([])
  const selectedBet = ref(null) // { match, selection, odds, label }
  const isLoading = ref(false)
  const isSubmitting = ref(false)
  const isDbWakingUp = ref(false)
  const isLoggingIn = ref(false)
  const isLiveConnected = ref(false)
  const isAuthenticated = ref(false)
  const authUserId = ref(1)
  const authRole = ref('')
  const authUsername = ref('')
  const toast = ref({ show: false, type: 'success', message: '' })

  const SESSION_KEY = 'mini_sportsbook_auth'

  function restoreSession() {
    try {
      const raw = sessionStorage.getItem(SESSION_KEY)
      if (!raw) return false
      const saved = JSON.parse(raw)
      if (!saved?.token || !saved?.role) return false
      if (saved.expiresAt && new Date(saved.expiresAt) <= new Date()) {
        sessionStorage.removeItem(SESSION_KEY)
        return false
      }
      setAuthToken(saved.token)
      authUserId.value = saved.userId || 1
      authRole.value = saved.role
      authUsername.value = saved.username
      isAuthenticated.value = true
      return true
    } catch {
      sessionStorage.removeItem(SESSION_KEY)
      return false
    }
  }

  async function applyAuthSession(auth, welcomeText) {
    setAuthToken(auth.token)
    authUserId.value = auth.userId
    authRole.value = auth.role
    authUsername.value = auth.username
    isAuthenticated.value = true
    sessionStorage.setItem(SESSION_KEY, JSON.stringify(auth))
    showToast(welcomeText)
    await refreshAll()
    if (auth.role === 'Trader' || auth.role === 'Admin') {
      // Load reports without blocking login redirect
      refreshReports()
    }
    connectLiveUpdates()
  }

  async function loginWithCredentials(username, password) {
    if (isLoggingIn.value) return
    isLoggingIn.value = true
    try {
      const auth = await sportsbookApi.login(username, password)
      await applyAuthSession(auth, `Welcome, ${auth.username} (${auth.role})`)
    } finally {
      isLoggingIn.value = false
    }
  }

  async function registerAccount(username, password) {
    if (isLoggingIn.value) return
    isLoggingIn.value = true
    try {
      const auth = await sportsbookApi.register(username, password)
      await applyAuthSession(auth, `Account created! Welcome ${auth.username} (+$10,000 demo balance)`)
    } finally {
      isLoggingIn.value = false
    }
  }

  function logout() {
    setAuthToken('')
    sessionStorage.removeItem(SESSION_KEY)
    isAuthenticated.value = false
    authUserId.value = 1
    authRole.value = ''
    authUsername.value = ''
    selectedBet.value = null
    reports.value = []
    bets.value = []
    showToast('Signed out')
  }

  async function deleteOwnAccount() {
    const res = await withSlowDbNotice(() => sportsbookApi.deleteOwnAccount())
    setAuthToken('')
    sessionStorage.removeItem(SESSION_KEY)
    isAuthenticated.value = false
    authUserId.value = 1
    authRole.value = ''
    authUsername.value = ''
    selectedBet.value = null
    reports.value = []
    bets.value = []
    showToast(res.message || 'Account deleted.')
  }

  async function withSlowDbNotice(action) {
    let noticeTimer = setTimeout(() => {
      isDbWakingUp.value = true
      showToast('Waking up Azure SQL Serverless (free tier), please wait ~15-30s...', 'success')
    }, 2500)

    try {
      return await action()
    } finally {
      clearTimeout(noticeTimer)
      isDbWakingUp.value = false
    }
  }

  let hubConnection = null

  function getHubUrl() {
    const apiBase = import.meta.env.VITE_API_BASE_URL || 'http://localhost:5050/api'
    return `${apiBase.replace(/\/api\/?$/, '')}/hubs/sportsbook`
  }

  async function connectLiveUpdates() {
    if (hubConnection) return

    hubConnection = new HubConnectionBuilder()
      .withUrl(getHubUrl())
      .withAutomaticReconnect()
      .configureLogging(LogLevel.Warning)
      .build()

    hubConnection.on('MarketUpdated', (updatedMatch) => {
      const idx = matches.value.findIndex((m) => m.id === updatedMatch.id)
      if (idx !== -1) {
        matches.value[idx] = updatedMatch
      }

      if (selectedBet.value?.match?.id === updatedMatch.id) {
        if (updatedMatch.status !== 'Open') {
          selectedBet.value = null
          showToast(`Market locked: ${updatedMatch.homeTeam} vs ${updatedMatch.awayTeam}`, 'error')
        } else {
          const oddsMap = {
            Home: updatedMatch.homeOdds,
            Draw: updatedMatch.drawOdds,
            Away: updatedMatch.awayOdds
          }
          selectedBet.value = {
            ...selectedBet.value,
            match: updatedMatch,
            odds: oddsMap[selectedBet.value.selection]
          }
          showToast(`Live odds updated: ${updatedMatch.homeTeam} vs ${updatedMatch.awayTeam}`)
        }
      } else {
        showToast(`Live update: ${updatedMatch.homeTeam} vs ${updatedMatch.awayTeam} (${updatedMatch.status})`)
      }
    })

    hubConnection.on('MatchSettled', () => {
      if (isAuthenticated.value) {
        refreshAll()
        showToast('Match settled! Balances and results updated live.')
      } else {
        refreshMatches()
        showToast('Match settled! Market results updated live.')
      }
    })

    hubConnection.on('DemoReset', () => {
      selectedBet.value = null
      if (isAuthenticated.value) {
        refreshAll()
      } else {
        refreshMatches()
      }
      showToast('Demo data reset live.')
    })

    hubConnection.onreconnecting(() => {
      isLiveConnected.value = false
    })

    hubConnection.onreconnected(() => {
      isLiveConnected.value = true
    })

    hubConnection.onclose(() => {
      isLiveConnected.value = false
    })

    try {
      await hubConnection.start()
      isLiveConnected.value = true
    } catch {
      isLiveConnected.value = false
    }
  }

  let toastTimer = null
  function showToast(message, type = 'success') {
    toast.value = { show: true, type, message }
    clearTimeout(toastTimer)
    toastTimer = setTimeout(() => {
      toast.value.show = false
    }, 3500)
  }

  async function refreshMatches(retryOnce = true) {
    isLoading.value = true
    try {
      matches.value = await sportsbookApi.getMatches()
    } catch (err) {
      if (retryOnce) {
        showToast('Azure SQL is waking up from idle pause, retrying...', 'success')
        await new Promise((resolve) => setTimeout(resolve, 2500))
        return await refreshMatches(false)
      }
      showToast(`Failed to load matches: ${err.message}`, 'error')
    } finally {
      isLoading.value = false
    }
  }

  async function refreshAll(retryOnce = true) {
    isLoading.value = true
    try {
      const uid = authUserId.value || 1
      const [userData, matchesData, betsData] = await Promise.all([
        sportsbookApi.getUser(uid),
        sportsbookApi.getMatches(),
        sportsbookApi.getUserBets(uid)
      ])
      user.value = userData
      matches.value = matchesData
      bets.value = betsData
    } catch (err) {
      if (retryOnce) {
        showToast('Azure SQL is waking up from idle pause, retrying...', 'success')
        await new Promise((resolve) => setTimeout(resolve, 2500))
        return await refreshAll(false)
      }
      showToast(`Failed to load data: ${err.message}`, 'error')
    } finally {
      isLoading.value = false
    }
  }

  async function refreshReports() {
    try {
      reports.value = await sportsbookApi.getHotMatchReports()
    } catch (err) {
      showToast(`Failed to load reports: ${err.message}`, 'error')
    }
  }

  function selectOdds(match, selection) {
    if (match.status !== 'Open') return
    const map = {
      Home: { odds: match.homeOdds, label: `Home Win (${match.homeTeam})` },
      Draw: { odds: match.drawOdds, label: 'Draw' },
      Away: { odds: match.awayOdds, label: `Away Win (${match.awayTeam})` }
    }
    selectedBet.value = {
      match,
      selection,
      odds: map[selection].odds,
      label: map[selection].label
    }
  }

  async function submitBet(stake) {
    if (!selectedBet.value || isSubmitting.value) return
    isSubmitting.value = true
    try {
      // Generate a unique UUID IdempotencyKey per bet to prevent duplicate charges on retries
      const idempotencyKey = crypto.randomUUID
        ? crypto.randomUUID()
        : `bet-${Date.now()}-${Math.random().toString(16).slice(2)}`

      const res = await withSlowDbNotice(() =>
        sportsbookApi.placeBet({
          userId: user.value.id,
          matchId: selectedBet.value.match.id,
          selection: selectedBet.value.selection,
          stake: Number(stake),
          idempotencyKey
        })
      )

      showToast(`Bet #${res.id} placed! Potential payout: $${res.potentialPayout.toLocaleString()}`)
      selectedBet.value = null
      await refreshAll()
    } catch (err) {
      showToast(err.message, 'error')
    } finally {
      isSubmitting.value = false
    }
  }

  async function topUp(amount = 1000) {
    try {
      const res = await withSlowDbNotice(() => sportsbookApi.topUp(user.value.id, amount))
      user.value.balance = res.balance
      showToast(`Top-up successful! +$${amount.toLocaleString()}`)
    } catch (err) {
      showToast(err.message, 'error')
    }
  }

  async function updateMatchOdds(matchId, payload) {
    try {
      await withSlowDbNotice(() => sportsbookApi.updateOdds(matchId, payload))
      showToast(`Match #${matchId} odds updated`)
      await Promise.all([refreshAll(), refreshReports()])
    } catch (err) {
      showToast(err.message, 'error')
    }
  }

  async function settleMatch(matchId, result) {
    try {
      const res = await withSlowDbNotice(() => sportsbookApi.settleMatch(matchId, result))
      showToast(
        `Settled! ${res.settledBets} bet(s) evaluated, ${res.wonBets} won, total payout $${Number(res.totalPayout).toLocaleString()}`
      )
      await Promise.all([refreshAll(), refreshReports()])
    } catch (err) {
      showToast(err.message, 'error')
    }
  }

  async function resetDemo() {
    try {
      await withSlowDbNotice(() => sportsbookApi.resetDemo())
      selectedBet.value = null
      showToast('Demo data reset! Matches reopened & balance restored to $10,000.')
      await Promise.all([refreshAll(), refreshReports()])
    } catch (err) {
      showToast(err.message, 'error')
    }
  }

  return {
    user,
    matches,
    bets,
    reports,
    selectedBet,
    isLoading,
    isSubmitting,
    isDbWakingUp,
    isLoggingIn,
    isLiveConnected,
    isAuthenticated,
    authUserId,
    authRole,
    authUsername,
    toast,
    showToast,
    restoreSession,
    loginWithCredentials,
    registerAccount,
    logout,
    deleteOwnAccount,
    connectLiveUpdates,
    refreshMatches,
    refreshAll,
    refreshReports,
    selectOdds,
    submitBet,
    topUp,
    updateMatchOdds,
    settleMatch,
    resetDemo
  }
})
