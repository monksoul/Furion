import { fileURLToPath } from 'node:url';
import react from '@vitejs/plugin-react';
import { astryxStylex } from '@astryxdesign/build/vite';
import { defineConfig } from 'vitest/config';

export default defineConfig({
  plugins: [astryxStylex(), react()],
  resolve: {
    alias: {
      '@': fileURLToPath(new URL('./src', import.meta.url))
    }
  },
  test: {
    environment: 'jsdom',
    setupFiles: ['./tests/setup.ts'],
    include: ['tests/**/*.test.{ts,tsx}'],
    restoreMocks: true,
    // 并行跑满 CPU 时，带数据回读的交互用例可能超过默认 5 秒；放宽超时不改变断言。
    testTimeout: 15000,
    hookTimeout: 15000
  }
});
