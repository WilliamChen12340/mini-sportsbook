<script setup>
import { computed } from 'vue'
import { useSportsbookStore } from '../stores/sportsbookStore'
import MatchList from '../components/MatchList.vue'
import BetSlip from '../components/BetSlip.vue'

const store = useSportsbookStore()
const isTrader = computed(() => store.authRole === 'Trader' || store.authRole === 'Admin')
</script>

<template>
  <div :class="isTrader ? 'markets-readonly' : 'betting-grid'">
    <MatchList
      :matches="store.matches"
      :selected-bet="isTrader ? null : store.selectedBet"
      :loading="store.isLoading"
      @select-odds="(m, s) => { if (!isTrader) store.selectOdds(m, s) }"
    />
    <BetSlip v-if="!isTrader" />
  </div>
</template>
