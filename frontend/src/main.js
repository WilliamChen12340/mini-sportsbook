import { createApp } from 'vue'
import { createPinia } from 'pinia'
import App from './App.vue'
import './style.css'

// 建立 Vue 3 實例並掛載 Pinia 全域狀態管理
const app = createApp(App)
app.use(createPinia())
app.mount('#app')
