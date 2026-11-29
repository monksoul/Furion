'use client';

import { create } from 'zustand';
import type { Account } from '@/lib/api/schemas';

/**
 * 控制台外壳的认证状态。
 *
 * `booting` 是恢复浏览器会话的过渡态；`unavailable` 表示宿主暂时不可达，
 * 与「未登录」区分开，界面给出的下一步不同。
 */
export type SessionStatus = 'booting' | 'anonymous' | 'authenticated' | 'unavailable';

interface SessionState {
  status: SessionStatus;
  account: Account | null;
  setBooting: () => void;
  setAuthenticated: (account: Account) => void;
  setAnonymous: () => void;
  setUnavailable: () => void;
}

/** 当前会话与账户能力；全站唯一来源。 */
export const useSession = create<SessionState>()((set) => ({
  status: 'booting',
  account: null,
  setBooting: () => set({ status: 'booting', account: null }),
  setAuthenticated: (account) => set({ status: 'authenticated', account }),
  setAnonymous: () => set({ status: 'anonymous', account: null }),
  setUnavailable: () => set({ status: 'unavailable', account: null })
}));
