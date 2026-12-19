<script setup>
import { useSportsbookStore } from '../stores/sportsbookStore'
import MatchList from '../components/MatchList.vue'
import BetSlip from '../components/BetSlip.vue'

const store = useSportsbookStore()
</script>

<template>
  <div class="betting-grid">
    <MatchList
      :matches="store.matches"
      :selected-bet="store.selectedBet"
      :loading="store.isLoading"
      @select-odds="store.selectOdds"
    />
    <BetSlip />
  </div>
</template>
