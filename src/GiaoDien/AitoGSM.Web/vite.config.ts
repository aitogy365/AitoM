import react from '@vitejs/plugin-react'
import { cpSync, createReadStream, existsSync, statSync } from 'node:fs'
import { extname, join, normalize } from 'node:path'
import { fileURLToPath } from 'node:url'
import { defineConfig, type Plugin } from 'vite'

const here = fileURLToPath(new URL('.', import.meta.url))
const cesiumSrc = join(here, 'node_modules', 'cesium', 'Build', 'Cesium')
const CESIUM_DIRS = ['Workers', 'Assets', 'ThirdParty', 'Widgets']
const MIME: Record<string, string> = { '.js': 'text/javascript', '.json': 'application/json', '.css': 'text/css', '.wasm': 'application/wasm', '.png': 'image/png', '.jpg': 'image/jpeg', '.svg': 'image/svg+xml', '.xml': 'application/xml' }

/**
 * 3D bản sao số (CesiumJS tự chủ – Apache 2.0, chủ dự án 15/12/2026): chép Workers / Assets / ThirdParty / Widgets của Cesium vào dist/cesium khi build
 * và phục vụ /app/cesium/* khi chạy thử. Không dùng Cesium ion (không phụ thuộc dịch vụ trả phí, chạy được bản không Internet).
 */
function cesiumStatic(): Plugin {
  return {
    name: 'aito-cesium-static',
    configureServer(server) {
      server.middlewares.use('/app/cesium', (req, res, next) => {
        const rel = normalize(decodeURIComponent((req.url ?? '/').split('?')[0])).replace(/^([/\\])+/, '')
        const file = join(cesiumSrc, rel)
        if (!file.startsWith(cesiumSrc) || !existsSync(file) || !statSync(file).isFile()) return next()
        res.setHeader('Content-Type', MIME[extname(file)] ?? 'application/octet-stream')
        createReadStream(file).pipe(res)
      })
    },
    closeBundle() {
      for (const d of CESIUM_DIRS) cpSync(join(cesiumSrc, d), join(here, 'dist', 'cesium', d), { recursive: true })
    },
  }
}

// Giao diện AitoGSM: build tĩnh, được API ASP.NET Core phục vụ cùng tên miền (cookie + CSRF, không CORS).
export default defineConfig({
  // WEB-01 (AITOGY-GSM-WEB-R01): SPA chạy dưới /app/ – gốc «/» là trang giới thiệu tĩnh (src/TrangGioiThieu). Liên kết cũ /#/… được trang gốc chuyển sang /app/#/….
  base: '/app/',
  plugins: [react(), cesiumStatic()],
  build: { outDir: 'dist', sourcemap: false, chunkSizeWarningLimit: 6000 },
  // Worker MapLibre 6 chạy dạng module (new Worker(url, { type: 'module' })) – cùng tên miền, không cần blob: trong CSP.
  worker: { format: 'es' },
  server: { proxy: { '/api': 'http://localhost:5080', '/health': 'http://localhost:5080' } },
})
