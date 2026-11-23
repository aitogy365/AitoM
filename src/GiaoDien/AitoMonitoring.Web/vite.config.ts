import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// Giao diện AitoMonitoring: build tĩnh, được API ASP.NET Core phục vụ cùng tên miền (cookie + CSRF, không CORS).
export default defineConfig({
  plugins: [react()],
  build: { outDir: 'dist', sourcemap: false },
  server: { proxy: { '/api': 'http://localhost:5080', '/health': 'http://localhost:5080' } },
})
