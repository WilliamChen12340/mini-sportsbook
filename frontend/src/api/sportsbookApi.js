import axios from 'axios'

// 建立 Axios 實例：集中管理後端 Web API 網址與錯誤攔截
const api = axios.create({
  baseURL: import.meta.env.VITE_API_BASE_URL || 'http://localhost:5050/api',
  timeout: 10000,
  headers: { 'Content-Type': 'application/json' }
})

// Response 攔截器：統一把後端 GlobalExceptionMiddleware 回傳的錯誤訊息取出來
api.interceptors.response.use(
  (res) => res.data,
  (err) => {
    const message = err.response?.data?.error || err.message || '網路連線錯誤'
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
  getHotMatchReports: () => api.get('/reports/hot-matches')
}
