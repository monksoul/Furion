'use client';

import { apiRequest } from '@/lib/api/client';
import { resetApiPrefix } from '@/lib/api/base';
import { clearSession, getAccessToken, getProvider } from '@/lib/auth/session';
import { SESSION_KEYS } from '@/lib/constants';
import { useSession } from '@/stores/session';
import { useTasks } from '@/stores/tasks';

/** 本地退出，并请求宿主撤销当前用户令牌 */
export async function signOut(): Promise<{ revoked: boolean }> {
  const provider = getProvider();
  const attempted = provider !== null && getAccessToken() !== null;
  let revoked = false;
  if (attempted) {
    try {
      await apiRequest<void>('auth/' + encodeURIComponent(provider) + '/logout', {
        method: 'POST',
        retryAuth: false,
        timeoutMs: 10_000
      });
      revoked = true;
    } catch {
      revoked = false;
    }
  }
  clearSession();
  resetApiPrefix();
  useSession.getState().setAnonymous();
  useTasks.setState({ tasks: [] });
  if (attempted && !revoked) {
    try {
      window.sessionStorage.setItem(SESSION_KEYS.flash, 'auth.revokeFailed');
    } catch {
      // 会话存储被禁用时只丢失提示
    }
  }
  return { revoked };
}
