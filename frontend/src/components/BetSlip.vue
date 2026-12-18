<script setup>
import { ref, computed } from 'vue'
import { useSportsbookStore } from '../stores/sportsbookStore'

const store = useSportsbookStore()
const stake = ref(500)
const quickAmounts = [100, 500, 1000, 5000]

// Reactive computed property: automatically recalculates potential payout when stake or odds change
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
      <h2>Bet Slip</h2>
    </div>

    <div v-if="!store.selectedBet" class="empty-slip">
      Select any open market odds on the left to place a bet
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

      <label class="field-label" for="stake-input">Stake Amount (USD)</label>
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
        <span>Potential Payout</span>
        <strong class="payout-value">${{ Number(potentialPayout).toLocaleString() }}</strong>
      </div>

      <p v-if="Number(stake) > Number(store.user.balance)" class="warn-text">
        Insufficient balance (Available: ${{ Number(store.user.balance).toLocaleString() }})
      </p>

      <button
        class="submit-btn"
        :disabled="!canSubmit"
        @click="store.submitBet(stake)"
      >
        {{ store.isSubmitting ? (store.isDbWakingUp ? 'Waking up Azure SQL...' : 'Placing Bet...') : 'Place Bet' }}
      </button>

      <p v-if="store.isSubmitting && store.isDbWakingUp" class="muted" style="margin-top: 8px; font-size: 0.8rem;">
        Azure SQL Serverless (free tier) is resuming from idle pause (~15–30s on first write).
      </p>
    </div>
  </aside>
</template>
