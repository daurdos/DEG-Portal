import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";

export default defineConfig({
  plugins: [react()],
  server: {
    // Локальная разработка: запросы /api уходят на бэкенд
    proxy: { "/api": "http://localhost:8080" },
  },
});
