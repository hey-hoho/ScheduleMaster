import '@fontsource/barlow/latin-500.css'
import '@fontsource/barlow/latin-600.css'
import '@fontsource/barlow/latin-700.css'
import '@fontsource-variable/noto-sans-sc'
import './styles.css'
import { createApp } from 'vue'
import App from './App.vue'
import { startClock } from './lib/time'
import { router } from './router'

startClock()
createApp(App).use(router).mount('#app')
