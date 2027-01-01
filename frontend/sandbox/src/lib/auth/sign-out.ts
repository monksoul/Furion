'use client';

import { apiRequest } from '@/lib/api/client';
import { resetApiPrefix } from '@/lib/api/base';
import { clearSession, getAccessToken, getProvider } from '@/lib/auth/session';
import { clearSessionScopedState } from '@/lib/auth/session-cleanup';
import { SESSION_KEYS } from '@/lib/constants';
import { useSession } from '@/stores/session';

/** 本地退出 */
export async function signOut(): Promise<{ revoked: boolean }> {
  const provider = getProvider();
  const attempted = provider !== null && getAccessToken() !== null;
  let revoked = false;
  if (attempted) {
    try {
      await apiRequest<void>('auth/' + encodeURIComponent(provider) + '/logout', {
        method: 'POST',
        retryAuth: false,
        timeoutMs: 10_000,
      });
      revoked = true;
    } catch {
      revoked = false;
    }
  }
  clearSession();
  resetApiPrefix();
  useSession.getState().setAnonymous();
  clearSessionScopedState();
  if (attempted && !revoked) {
    try {
      window.sessionStorage.setItem(SESSION_KEYS.flash, 'auth.revokeFailed');
    } catch {
      void 0;
    }
  }
  return { revoked };
}
