<script setup>
import { computed } from 'vue'
import { useRouter } from 'vue-router'
import { useSportsbookStore } from '../stores/sportsbookStore'
import MatchList from '../components/MatchList.vue'
import BetSlip from '../components/BetSlip.vue'

const store = useSportsbookStore()
const router = useRouter()
const isTrader = computed(() => store.authRole === 'Trader' || store.authRole === 'Admin')
const isReadOnly = computed(() => !store.isAuthenticated || isTrader.value)

function handleSelectOdds(match, selection) {
  if (!store.isAuthenticated) {
    store.showToast('Please sign in to place a bet.', 'error')
    router.push('/login')
    return
  }
  if (!isTrader.value) {
    store.selectOdds(match, selection)
  }
}
</script>

<template>
  <div :class="isReadOnly ? 'markets-readonly' : 'betting-grid'">
    <MatchList
      :matches="store.matches"
      :selected-bet="isReadOnly ? null : store.selectedBet"
      :loading="store.isLoading"
      @select-odds="handleSelectOdds"
    />
    <BetSlip v-if="!isReadOnly" />
  </div>
</template>
