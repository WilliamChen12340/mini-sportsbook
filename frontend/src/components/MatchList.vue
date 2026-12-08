<script setup>
// 父子元件溝通 (面試必考)：透過 defineProps 接收資料，透過 defineEmits 通知父元件事件
defineProps({
  matches: { type: Array, required: true },
  selectedBet: { type: Object, default: null }
})

const emit = defineEmits(['select-odds'])

function isSelected(matchId, selection, selectedBet) {
  return selectedBet?.match?.id === matchId && selectedBet?.selection === selection
}

function statusLabel(status) {
  return { Open: '開放下注', Locked: '已封盤', Settled: '已開獎' }[status] || status
}
</script>

<template>
  <section class="panel">
    <div class="panel-header">
      <h2>熱門賽事盤口</h2>
      <span class="hint">點選賠率加入右側投注單</span>
    </div>

    <div class="match-list">
      <article v-for="match in matches" :key="match.id" class="match-card">
        <div class="match-meta">
          <span class="league-badge">{{ match.league }}</span>
          <span class="status-pill" :class="match.status.toLowerCase()">
            {{ statusLabel(match.status) }}
            <template v-if="match.result"> · 結果：{{ match.result }}</template>
          </span>
        </div>

        <div class="match-teams">
          <strong>{{ match.homeTeam }}</strong>
          <span class="vs">VS</span>
          <strong>{{ match.awayTeam }}</strong>
        </div>

        <div class="odds-grid">
          <button
            class="odds-btn"
            :class="{ active: isSelected(match.id, 'Home', selectedBet) }"
            :disabled="match.status !== 'Open'"
            @click="emit('select-odds', match, 'Home')"
          >
            <span class="odds-label">主勝</span>
            <span class="odds-value">{{ Number(match.homeOdds).toFixed(2) }}</span>
          </button>

          <button
            class="odds-btn"
            :class="{ active: isSelected(match.id, 'Draw', selectedBet) }"
            :disabled="match.status !== 'Open'"
            @click="emit('select-odds', match, 'Draw')"
          >
            <span class="odds-label">和局</span>
            <span class="odds-value">{{ Number(match.drawOdds).toFixed(2) }}</span>
          </button>

          <button
            class="odds-btn"
            :class="{ active: isSelected(match.id, 'Away', selectedBet) }"
            :disabled="match.status !== 'Open'"
            @click="emit('select-odds', match, 'Away')"
          >
            <span class="odds-label">客勝</span>
            <span class="odds-value">{{ Number(match.awayOdds).toFixed(2) }}</span>
          </button>
        </div>
      </article>
    </div>
  </section>
</template>
