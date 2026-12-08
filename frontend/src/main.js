import { createApp } from 'vue'
import { createPinia } from 'pinia'
import App from './App.vue'
import './style.css'

// Initialize Vue 3 application with Pinia global state management
const app = createApp(App)
app.use(createPinia())
app.mount('#app')
