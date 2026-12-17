import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'

// Em Docker, o frontend acessa a API pelo nome do serviço (ex.: http://api:8080).
// Fora do Docker, o padrão é a API rodando na porta 5020 do host.
const apiProxyTarget = process.env.API_PROXY_TARGET || 'http://localhost:5020'

export default defineConfig({
  plugins: [react()],
  server: {
    host: '0.0.0.0',
    proxy: {
      '/api': {
        target: apiProxyTarget,
        changeOrigin: true
      },
      '/uploads': {
        target: apiProxyTarget,
        changeOrigin: true
      }
    }
  }
})
