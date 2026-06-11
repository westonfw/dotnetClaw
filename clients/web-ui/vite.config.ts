import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';

const gatewayProxyTarget = process.env.VITE_GATEWAY_PROXY_TARGET ?? 'http://localhost:5080';

export default defineConfig({
  plugins: [react()],
  server: {
    proxy: {
      '/api': gatewayProxyTarget,
      '/health': gatewayProxyTarget,
    },
  },
});
