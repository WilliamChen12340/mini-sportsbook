import { createApp } from 'vue'
import { createPinia } from 'pinia'
import App from './App.vue'
import router from './router'
import './style.css'

// Initialize Vue 3 application with Pinia global state and Vue Router
const app = createApp(App)
app.use(createPinia())
app.use(router)
app.mount('#app')
