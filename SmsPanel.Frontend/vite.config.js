import { defineConfig } from "vite";
import vue from "@vitejs/plugin-vue";

export default defineConfig({
  plugins: [vue()],
  server: {
    proxy: {
      "/api": {
        target: process.env.SMS_API_PROXY || "http://localhost:5080",
        changeOrigin: true,
      },
    },
  },
});
