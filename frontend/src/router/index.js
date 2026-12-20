import { createRouter, createWebHistory } from 'vue-router'
import { useSportsbookStore } from '../stores/sportsbookStore'

const routes = [
  {
    path: '/login',
    name: 'login',
    component: () => import('../components/LoginView.vue'),
    meta: { public: true }
  },
  {
    path: '/markets',
    name: 'markets',
    component: () => import('../views/MarketsView.vue'),
    meta: { requiresAuth: true }
  },
  {
    path: '/my-bets',
    name: 'my-bets',
    component: () => import('../views/MyBetsView.vue'),
    meta: { requiresAuth: true }
  },
  {
    path: '/admin',
    name: 'admin',
    // Lazy-loaded chunk: Players never download the Trader/Admin console bundle
    component: () => import('../components/AdminPanel.vue'),
    meta: { requiresAuth: true, roles: ['Trader', 'Admin'] }
  },
  {
    path: '/:pathMatch(.*)*',
    redirect: '/markets'
  }
]

const router = createRouter({
  history: createWebHistory(),
  routes
})

// Navigation Guard: enforce JWT authentication & RBAC roles on client-side routes
router.beforeEach((to) => {
  const store = useSportsbookStore()

  if (!store.isAuthenticated) {
    store.restoreSession()
  }

  const isTrader = store.authRole === 'Trader' || store.authRole === 'Admin'

  if (to.meta.requiresAuth && !store.isAuthenticated) {
    return { name: 'login' }
  }

  if (to.name === 'login' && store.isAuthenticated) {
    return { name: isTrader ? 'admin' : 'markets' }
  }

  if (to.meta.roles && !to.meta.roles.includes(store.authRole)) {
    store.showToast('403 Forbidden: Trader/Admin role required.', 'error')
    return { name: 'markets' }
  }

  return true
})

// Auto-recover if an open browser tab requests an outdated lazy-loaded JS chunk after a new deploy
router.onError((err, to) => {
  const msg = err?.message || ''
  if (
    msg.includes('Failed to fetch dynamically imported module') ||
    msg.includes('Importing a module script failed')
  ) {
    window.location.assign(to.fullPath)
  }
})

export default router
