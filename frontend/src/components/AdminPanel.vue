<script setup>
import { reactive, watch } from 'vue'
import { useSportsbookStore } from '../stores/sportsbookStore'

const store = useSportsbookStore()
const drafts = reactive({})

// 監聽 matches 變動，同步初始化每場賽事的控盤編輯表單
watch(
  () => store.matches,
  (list) => {
    for (const m of list) {
      drafts[m.id] = {
        homeOdds: m.homeOdds,
        drawOdds: m.drawOdds,
        awayOdds: m.awayOdds,
        status: m.status
      }
    }
  },
  { immediate: true }
)

function saveOdds(matchId) {
  const d = drafts[matchId]
  store.updateMatchOdds(matchId, {
    homeOdds: Number(d.homeOdds),
    drawOdds: Number(d.drawOdds),
    awayOdds: Number(d.awayOdds),
    status: d.status
  })
}
</script>

<template>
  <div class="admin-layout">
    <section class="panel">
      <div class="panel-header">
        <h2>控盤後台（調賠率 / 封盤 / 開獎派彩）</h2>
      </div>

      <div class="admin-list">
        <div v-for="match in store.matches" :key="match.id" class="admin-card">
          <div class="admin-title">
            <span class="league-badge">{{ match.league }}</span>
            <strong>{{ match.homeTeam }} vs {{ match.awayTeam }}</strong>
            <span class="status-pill" :class="match.status.toLowerCase()">{{ match.status }}</span>
          </div>

          <div v-if="match.status !== 'Settled' && drafts[match.id]" class="admin-controls">
            <label>
              主勝
              <input v-model.number="drafts[match.id].homeOdds" type="number" step="0.05" min="1.01" />
            </label>
            <label>
              和局
              <input v-model.number="drafts[match.id].drawOdds" type="number" step="0.05" min="1.01" />
            </label>
            <label>
              客勝
              <input v-model.number="drafts[match.id].awayOdds" type="number" step="0.05" min="1.01" />
            </label>
            <label>
              狀態
              <select v-model="drafts[match.id].status">
                <option value="Open">Open (開盤)</option>
                <option value="Locked">Locked (封盤)</option>
              </select>
            </label>
            <button class="secondary-btn" @click="saveOdds(match.id)">更新盤口</button>
          </div>

          <div v-if="match.status !== 'Settled'" class="settle-row">
            <span class="hint">一鍵開獎並派彩：</span>
            <button class="settle-btn" @click="store.settleMatch(match.id, 'Home')">主勝 ({{ match.homeTeam }})</button>
            <button class="settle-btn" @click="store.settleMatch(match.id, 'Draw')">和局</button>
            <button class="settle-btn" @click="store.settleMatch(match.id, 'Away')">客勝 ({{ match.awayTeam }})</button>
          </div>
          <div v-else class="hint">
            已開獎結算 · 開獎結果：<strong>{{ match.result }}</strong>
          </div>
        </div>
      </div>
    </section>

    <section class="panel">
      <div class="panel-header">
        <h2>熱門賽事損益報表（Dapper 原生 T-SQL 查詢）</h2>
      </div>
      <table class="data-table">
        <thead>
          <tr>
            <th>聯盟</th>
            <th>賽事</th>
            <th>狀態</th>
            <th>總注數</th>
            <th>總投注額</th>
            <th>總派彩</th>
            <th>莊家淨損益</th>
          </tr>
        </thead>
        <tbody>
          <tr v-for="row in store.reports" :key="row.matchId">
            <td>{{ row.league }}</td>
            <td>{{ row.matchTitle }}</td>
            <td>{{ row.status }}</td>
            <td>{{ row.totalBets }}</td>
            <td>${{ Number(row.totalStake).toLocaleString() }}</td>
            <td>${{ Number(row.totalPayout).toLocaleString() }}</td>
            <td :class="row.houseNetProfit >= 0 ? 'profit-pos' : 'profit-neg'">
              ${{ Number(row.houseNetProfit).toLocaleString() }}
            </td>
          </tr>
        </tbody>
      </table>
    </section>
  </div>
</template>
