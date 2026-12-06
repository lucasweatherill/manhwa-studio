import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'
import tailwindcss from '@tailwindcss/vite'

// Builds into the API's wwwroot so `dotnet run` serves the app. `npm run dev` proxies /api to the running API.
export default defineConfig({
  plugins: [react(), tailwindcss()],
  build: {
    outDir: '../src/Manhwa.Api/wwwroot',
    emptyOutDir: true,
  },
  server: {
    proxy: { '/api': 'http://localhost:5180' },
  },
})
