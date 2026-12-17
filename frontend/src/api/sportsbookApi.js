import axios from 'axios'

// Centralized Axios client with base URL and unified error handling
const api = axios.create({
  baseURL: import.meta.env.VITE_API_BASE_URL || 'http://localhost:5050/api',
  timeout: 30000,
  headers: { 'Content-Type': 'application/json' }
})

// Response interceptor: unwrap data and normalize backend error messages
api.interceptors.response.use(
  (res) => res.data,
  (err) => {
    const message = err.response?.data?.error || err.message || 'Network error'
    return Promise.reject(new Error(message))
  }
)

export const sportsbookApi = {
  getMatches: () => api.get('/matches'),
  getUser: (userId = 1) => api.get(`/users/${userId}`),
  topUp: (userId, amount) => api.post(`/users/${userId}/topup`, { amount }),
  placeBet: (payload) => api.post('/bets', payload),
  getUserBets: (userId = 1) => api.get('/bets', { params: { userId } }),
  updateOdds: (matchId, payload) => api.put(`/admin/matches/${matchId}/odds`, payload),
  settleMatch: (matchId, result) => api.post(`/admin/matches/${matchId}/settle`, { result }),
  getHotMatchReports: () => api.get('/reports/hot-matches'),
  resetDemo: () => api.post('/admin/reset-demo')
}
