<script setup>
import { ref, computed } from 'vue'
import { useSportsbookStore } from '../stores/sportsbookStore'

const store = useSportsbookStore()
const stake = ref(500)
const quickAmounts = [100, 500, 1000, 5000]

// computed 計算屬性：會自動追蹤 stake 與 selectedBet 變化並快取結果
const potentialPayout = computed(() => {
  if (!store.selectedBet || !stake.value || stake.value <= 0) return '0.00'
  return (Number(stake.value) * Number(store.selectedBet.odds)).toFixed(2)
})

const canSubmit = computed(() => {
  return (
    !!store.selectedBet &&
    !store.isSubmitting &&
    Number(stake.value) >= 10 &&
    Number(stake.value) <= Number(store.user.balance)
  )
})
</script>

<template>
  <aside class="panel bet-slip">
    <div class="panel-header">
      <h2>投注單 (Bet Slip)</h2>
    </div>

    <div v-if="!store.selectedBet" class="empty-slip">
      請先從左側點選任一開放賽事的賠率
    </div>

    <div v-else class="slip-body">
      <div class="slip-match">
        <div class="slip-title">
          {{ store.selectedBet.match.homeTeam }} vs {{ store.selectedBet.match.awayTeam }}
        </div>
        <div class="slip-pick">
          <span>{{ store.selectedBet.label }}</span>
          <strong class="odds-highlight">@ {{ Number(store.selectedBet.odds).toFixed(2) }}</strong>
        </div>
      </div>

      <label class="field-label" for="stake-input">下注金額 (TWD)</label>
      <input
        id="stake-input"
        v-model.number="stake"
        type="number"
        min="10"
        step="100"
        class="stake-input"
      />

      <div class="quick-amounts">
        <button
          v-for="amt in quickAmounts"
          :key="amt"
          type="button"
          class="chip-btn"
          @click="stake = amt"
        >
          ${{ amt }}
        </button>
      </div>

      <div class="payout-row">
        <span>預計派彩金額</span>
        <strong class="payout-value">${{ Number(potentialPayout).toLocaleString() }}</strong>
      </div>

      <p v-if="Number(stake) > Number(store.user.balance)" class="warn-text">
        餘額不足（目前餘額 ${{ Number(store.user.balance).toLocaleString() }}）
      </p>

      <button
        class="submit-btn"
        :disabled="!canSubmit"
        @click="store.submitBet(stake)"
      >
        {{ store.isSubmitting ? '交易送出中...' : '確認下注' }}
      </button>
    </div>
  </aside>
</template>
