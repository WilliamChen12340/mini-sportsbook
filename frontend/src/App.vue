<script setup>
import { ref, onMounted } from 'vue'
import { useSportsbookStore } from './stores/sportsbookStore'
import MatchList from './components/MatchList.vue'
import BetSlip from './components/BetSlip.vue'
import AdminPanel from './components/AdminPanel.vue'

const store = useSportsbookStore()
const activeTab = ref('betting') // 'betting' | 'history' | 'admin'

// Vue 生命週期 Hook (面試必考)：元件掛載到 DOM 後自動呼叫後端 API 載入初始資料
onMounted(() => {
  store.refreshAll()
})
</script>

<template>
  <div class="app-shell">
    <header class="topbar">
      <div class="brand">
        <span class="logo-dot"></span>
        <div>
          <h1>Mini Sportsbook</h1>
          <small>ASP.NET Core 8 · MSSQL · Vue 3</small>
        </div>
      </div>

      <nav class="tabs">
        <button :class="{ active: activeTab === 'betting' }" @click="activeTab = 'betting'">
          賽事投注
        </button>
        <button :class="{ active: activeTab === 'history' }" @click="activeTab = 'history'">
          我的注單 ({{ store.bets.length }})
        </button>
        <button :class="{ active: activeTab === 'admin' }" @click="activeTab = 'admin'">
          控盤後台 & 報表
        </button>
      </nav>

      <div class="wallet">
        <div>
          <span class="wallet-user">{{ store.user.username }}</span>
          <strong class="wallet-balance">${{ Number(store.user.balance).toLocaleString() }}</strong>
        </div>
        <button class="topup-btn" @click="store.topUp(1000)">+ $1,000</button>
      </div>
    </header>

    <div v-if="store.toast.show" class="toast" :class="store.toast.type">
      {{ store.toast.message }}
    </div>

    <main class="container">
      <!-- 分頁 1：賽事盤口 + 投注單 -->
      <div v-if="activeTab === 'betting'" class="betting-grid">
        <MatchList
          :matches="store.matches"
          :selected-bet="store.selectedBet"
          @select-odds="store.selectOdds"
        />
        <BetSlip />
      </div>

      <!-- 分頁 2：我的注單紀錄 -->
      <section v-else-if="activeTab === 'history'" class="panel">
        <div class="panel-header">
          <h2>我的注單紀錄</h2>
          <button class="secondary-btn" @click="store.refreshAll()">重新整理</button>
        </div>
        <div v-if="store.bets.length === 0" class="empty-slip">目前尚無下注紀錄</div>
        <table v-else class="data-table">
          <thead>
            <tr>
              <th>單號</th>
              <th>賽事</th>
              <th>選項</th>
              <th>鎖定賠率</th>
              <th>本金</th>
              <th>預計派彩</th>
              <th>實際派彩</th>
              <th>狀態</th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="bet in store.bets" :key="bet.id">
              <td>#{{ bet.id }}</td>
              <td>{{ bet.matchTitle }}</td>
              <td>{{ bet.selection }}</td>
              <td>{{ Number(bet.lockedOdds).toFixed(2) }}</td>
              <td>${{ Number(bet.stake).toLocaleString() }}</td>
              <td>${{ Number(bet.potentialPayout).toLocaleString() }}</td>
              <td>${{ Number(bet.actualPayout).toLocaleString() }}</td>
              <td>
                <span class="status-pill" :class="bet.status.toLowerCase()">{{ bet.status }}</span>
              </td>
            </tr>
          </tbody>
        </table>
      </section>

      <!-- 分頁 3：控盤與 Dapper 報表 -->
      <AdminPanel v-else />
    </main>
  </div>
</template>
