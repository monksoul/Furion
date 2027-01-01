'use client';

import { ApiError } from '@/lib/errors';
import { fetchSessionAccount } from '@/lib/api/hooks';
import { clearSession, hasRefreshToken, renewAccessToken } from '@/lib/auth/session';
import { clearSessionTasks } from '@/lib/auth/session-cleanup';
import { useSession } from '@/stores/session';

let booting: Promise<void> | null = null;

async function runBoot(force: boolean): Promise<void> {
  const session = useSession.getState();
  if (!force && session.status === 'authenticated') return;
  session.setBooting();
  if (!hasRefreshToken()) {
    session.setAnonymous();
    clearSessionTasks();
    return;
  }
  const renewal = await renewAccessToken();
  if (renewal === 'rejected') {
    clearSession();
    session.setAnonymous();
    clearSessionTasks();
    return;
  }
  if (renewal === 'transient') {
    session.setUnavailable();
    return;
  }
  try {
    session.setAuthenticated(await fetchSessionAccount());
  } catch (error) {
    if (error instanceof ApiError && (error.status === 401 || error.status === 403)) {
      clearSession();
      session.setAnonymous();
      clearSessionTasks();
      return;
    }
    session.setUnavailable();
  }
}

/** 恢复浏览器会话 */
export function bootSession(force = false): Promise<void> {
  if (force) {
    booting = null;
  }
  if (booting !== null) return booting;
  booting = runBoot(force).finally(() => {
    booting = null;
  });
  return booting;
}
