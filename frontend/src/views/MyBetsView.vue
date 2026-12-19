<script setup>
import { useSportsbookStore } from '../stores/sportsbookStore'

const store = useSportsbookStore()
</script>

<template>
  <section class="panel">
    <div class="panel-header">
      <h2>My Bet History</h2>
      <button class="secondary-btn" @click="store.refreshAll()">Refresh</button>
    </div>
    <div v-if="store.bets.length === 0" class="empty-slip">No bets placed yet</div>
    <table v-else class="data-table">
      <thead>
        <tr>
          <th>Ticket #</th>
          <th>Match</th>
          <th>Selection</th>
          <th>Locked Odds</th>
          <th>Stake</th>
          <th>Potential Payout</th>
          <th>Actual Payout</th>
          <th>Status</th>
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
</template>
