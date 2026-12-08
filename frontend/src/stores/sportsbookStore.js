import { defineStore } from 'pinia'
import { ref } from 'vue'
import { sportsbookApi } from '../api/sportsbookApi'

/**
 * Pinia 全域狀態管理：
 * 類似前端的集中式資料庫，讓 Navbar、賽事列表、投注單、控盤後台共享同一份會員餘額與盤口狀態
 */
export const useSportsbookStore = defineStore('sportsbook', () => {
  const user = ref({ id: 1, username: 'DemoPlayer', balance: 0 })
  const matches = ref([])
  const bets = ref([])
  const reports = ref([])
  const selectedBet = ref(null) // { match, selection, odds, label }
  const isSubmitting = ref(false)
  const toast = ref({ show: false, type: 'success', message: '' })

  let toastTimer = null
  function showToast(message, type = 'success') {
    toast.value = { show: true, type, message }
    clearTimeout(toastTimer)
    toastTimer = setTimeout(() => {
      toast.value.show = false
    }, 3500)
  }

  async function refreshAll() {
    try {
      const [userData, matchesData, betsData, reportsData] = await Promise.all([
        sportsbookApi.getUser(1),
        sportsbookApi.getMatches(),
        sportsbookApi.getUserBets(1),
        sportsbookApi.getHotMatchReports()
      ])
      user.value = userData
      matches.value = matchesData
      bets.value = betsData
      reports.value = reportsData
    } catch (err) {
      showToast(`載入失敗：${err.message}`, 'error')
    }
  }

  function selectOdds(match, selection) {
    if (match.status !== 'Open') return
    const map = {
      Home: { odds: match.homeOdds, label: `主勝 (${match.homeTeam})` },
      Draw: { odds: match.drawOdds, label: '和局 (Draw)' },
      Away: { odds: match.awayOdds, label: `客勝 (${match.awayTeam})` }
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
      // 每次點擊產生唯一 IdempotencyKey (UUID)，配合後端 Unique Index 防止重複扣款
      const idempotencyKey = crypto.randomUUID
        ? crypto.randomUUID()
        : `bet-${Date.now()}-${Math.random().toString(16).slice(2)}`

      const res = await sportsbookApi.placeBet({
        userId: user.value.id,
        matchId: selectedBet.value.match.id,
        selection: selectedBet.value.selection,
        stake: Number(stake),
        idempotencyKey
      })

      showToast(`下注成功！注單 #${res.id}，預計派彩 $${res.potentialPayout.toLocaleString()}`)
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
      const res = await sportsbookApi.topUp(user.value.id, amount)
      user.value.balance = res.balance
      showToast(`儲值成功！+$${amount.toLocaleString()}`)
    } catch (err) {
      showToast(err.message, 'error')
    }
  }

  async function updateMatchOdds(matchId, payload) {
    try {
      await sportsbookApi.updateOdds(matchId, payload)
      showToast(`賽事 #${matchId} 盤口更新成功`)
      await refreshAll()
    } catch (err) {
      showToast(err.message, 'error')
    }
  }

  async function settleMatch(matchId, result) {
    try {
      const res = await sportsbookApi.settleMatch(matchId, result)
      showToast(
        `開獎完成！共結算 ${res.settledBets} 筆注單，中獎 ${res.wonBets} 筆，總派彩 $${Number(res.totalPayout).toLocaleString()}`
      )
      await refreshAll()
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
    isSubmitting,
    toast,
    showToast,
    refreshAll,
    selectOdds,
    submitBet,
    topUp,
    updateMatchOdds,
    settleMatch
  }
})
