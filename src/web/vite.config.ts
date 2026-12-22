import { defineConfig } from 'vite'

export default defineConfig({
  build: { outDir: '../QuorraRutas.Web/wwwroot', emptyOutDir: true },
  server: { proxy: { '/api': 'http://localhost:5230' } },
})
