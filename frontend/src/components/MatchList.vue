<script setup>
import { ref, watch, onUnmounted } from 'vue'

// Parent-child communication: receive matches via defineProps and emit selection events via defineEmits
const props = defineProps({
  matches: { type: Array, required: true },
  selectedBet: { type: Object, default: null },
  loading: { type: Boolean, default: false }
})

const emit = defineEmits(['select-odds'])
const elapsedSec = ref(0)
let timer = null

watch(
  () => props.loading,
  (isLoading) => {
    clearInterval(timer)
    if (isLoading) {
      elapsedSec.value = 0
      timer = setInterval(() => {
        elapsedSec.value += 1
      }, 1000)
    }
  },
  { immediate: true }
)

onUnmounted(() => clearInterval(timer))

function isSelected(matchId, selection, selectedBet) {
  return selectedBet?.match?.id === matchId && selectedBet?.selection === selection
}

function statusLabel(status) {
  return { Open: 'Open', Locked: 'Locked', Settled: 'Settled' }[status] || status
}
</script>

<template>
  <section class="panel">
    <div class="panel-header">
      <h2>Live Markets</h2>
      <span class="hint">Select odds to add to your Bet Slip</span>
    </div>

    <div v-if="loading && matches.length === 0" class="loading-box">
      <div class="loading-text">
        Waking up Azure SQL (free tier) &amp; loading live markets... ({{ elapsedSec }}s)
      </div>
      <div class="progress-track">
        <div class="progress-bar"></div>
      </div>
      <small class="hint">First visit after 1h idle may take ~15–35s to resume the database</small>
    </div>

    <div v-else class="match-list">
      <article v-for="match in matches" :key="match.id" class="match-card">
        <div class="match-meta">
          <span class="league-badge">{{ match.league }}</span>
          <span class="status-pill" :class="match.status.toLowerCase()">
            {{ statusLabel(match.status) }}
            <template v-if="match.result"> · Result: {{ match.result }}</template>
          </span>
        </div>

        <div class="match-teams">
          <strong>{{ match.homeTeam }}</strong>
          <span class="vs">VS</span>
          <strong>{{ match.awayTeam }}</strong>
        </div>

        <div
          class="odds-grid"
          :style="{ gridTemplateColumns: match.drawOdds > 0 ? 'repeat(3, 1fr)' : 'repeat(2, 1fr)' }"
        >
          <button
            class="odds-btn"
            :class="{ active: isSelected(match.id, 'Home', selectedBet) }"
            :disabled="match.status !== 'Open'"
            @click="emit('select-odds', match, 'Home')"
          >
            <span class="odds-label">Home</span>
            <span class="odds-value">{{ Number(match.homeOdds).toFixed(2) }}</span>
          </button>

          <button
            v-if="match.drawOdds > 0"
            class="odds-btn"
            :class="{ active: isSelected(match.id, 'Draw', selectedBet) }"
            :disabled="match.status !== 'Open'"
            @click="emit('select-odds', match, 'Draw')"
          >
            <span class="odds-label">Draw</span>
            <span class="odds-value">{{ Number(match.drawOdds).toFixed(2) }}</span>
          </button>

          <button
            class="odds-btn"
            :class="{ active: isSelected(match.id, 'Away', selectedBet) }"
            :disabled="match.status !== 'Open'"
            @click="emit('select-odds', match, 'Away')"
          >
            <span class="odds-label">Away</span>
            <span class="odds-value">{{ Number(match.awayOdds).toFixed(2) }}</span>
          </button>
        </div>
      </article>
    </div>
  </section>
</template>
