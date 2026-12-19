import axios from 'axios'

let authToken = ''

export function setAuthToken(token) {
  authToken = token || ''
}

// Centralized Axios client with base URL, JWT Bearer header injection, and unified error handling
const api = axios.create({
  baseURL: import.meta.env.VITE_API_BASE_URL || 'http://localhost:5050/api',
  timeout: 65000,
  headers: { 'Content-Type': 'application/json' }
})

api.interceptors.request.use((config) => {
  if (authToken) {
    config.headers.Authorization = `Bearer ${authToken}`
  }
  return config
})

// Response interceptor: unwrap data and normalize backend error messages
api.interceptors.response.use(
  (res) => res.data,
  (err) => {
    const status = err.response?.status
    if (status === 403) {
      return Promise.reject(new Error('403 Forbidden: Trader/Admin JWT role required.'))
    }
    if (status === 401) {
      return Promise.reject(new Error(err.response?.data?.error || '401 Unauthorized: Authentication required.'))
    }
    const message = err.response?.data?.error || err.message || 'Network error'
    return Promise.reject(new Error(message))
  }
)

export const sportsbookApi = {
  demoLogin: (role) => api.post('/auth/demo-login', { role }),
  login: (username, password) => api.post('/auth/login', { username, password }),
  register: (username, password) => api.post('/auth/register', { username, password }),
  me: () => api.get('/auth/me'),
  getMatches: () => api.get('/matches'),
  getUser: (userId = 1) => api.get(`/users/${userId}`),
  topUp: (userId, amount) => api.post(`/users/${userId}/topup`, { amount }),
  deleteOwnAccount: () => api.delete('/users/me'),
  placeBet: (payload) => api.post('/bets', payload),
  getUserBets: (userId = 1) => api.get('/bets', { params: { userId } }),
  updateOdds: (matchId, payload) => api.put(`/admin/matches/${matchId}/odds`, payload),
  settleMatch: (matchId, result) => api.post(`/admin/matches/${matchId}/settle`, { result }),
  getHotMatchReports: () => api.get('/reports/hot-matches'),
  resetDemo: () => api.post('/admin/reset-demo')
}
