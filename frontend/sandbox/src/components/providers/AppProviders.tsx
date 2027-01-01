'use client';

import { useEffect, useLayoutEffect, useRef } from 'react';
import { useRouter } from 'next/navigation';
import { SWRConfig } from 'swr';
import { Theme } from '@astryxdesign/core/theme';
import { LayerProvider } from '@astryxdesign/core/Layer';
import { InternationalizationProvider } from '@astryxdesign/core/i18n';
import zhCN from '@astryxdesign/core/locales/zh-CN.generated.js';
import { themes, defaultThemeSlug } from '../../astryx-themes';
import type { AppLocale } from '@/lib/constants';
import { setApiPrefix } from '@/lib/api/base';
import { setRequestCulture } from '@/lib/api/culture';
import { useBootstrap } from '@/lib/api/hooks';
import { retryDelayFor } from '@/lib/errors';
import { SESSION_EXPIRED_EVENT } from '@/lib/auth/session';
import { clearSessionScopedState } from '@/lib/auth/session-cleanup';
import { bootSession } from '@/lib/auth/boot';
import { usePreferences, type ThemeMode } from '@/stores/preferences';
import { PREFERENCE_KEYS } from '@/lib/constants';
import { useTasks } from '@/stores/tasks';
import { useSession } from '@/stores/session';
import { useAppWindows } from '@/stores/app-windows';
import { AppLinkProvider } from '@/components/providers/AppLinkProvider';
import { reconcileOpenTasks } from '@/features/tasks/task-reconciliation';
import { useTaskFollowUpObserver } from '@/features/tasks/task-follow-up';
import { setQueryNavigator } from '@/lib/query';

/** 登录后同步宿主公布的 apiPrefix */
function BootstrapPrefixSync() {
  const status = useSession((state) => state.status);
  const canPlugins = useSession((state) => state.account?.capabilities.pluginsView === true);
  const bootstrap = useBootstrap({ enabled: status === 'authenticated' && canPlugins });

  useEffect(() => {
    if (bootstrap.data === undefined) return;
    setApiPrefix(bootstrap.data.apiPrefix);
  }, [bootstrap.data]);

  return null;
}

/** 把控制台跳转器接入 Next 路由 */
function QueryNavigationBridge() {
  const router = useRouter();

  useEffect(() => {
    setQueryNavigator((href) => router.push(href));
    return () => setQueryNavigator(null);
  }, [router]);

  return null;
}

/** 应用运行时属性 */
interface AppProvidersProps {
  /** 当前语言 */
  locale: AppLocale;
  /** 页面内容 */
  children: React.ReactNode;
}

/** 控制台共享的客户端运行时 */
export function AppProviders({ locale, children }: AppProvidersProps) {
  setRequestCulture(locale);
  const booted = useRef(false);
  const mode: ThemeMode = usePreferences((state) => state.theme);
  useTaskFollowUpObserver();

  useLayoutEffect(() => {
    let stored: string | null;
    try {
      stored = window.localStorage.getItem(PREFERENCE_KEYS.theme);
    } catch {
      stored = null;
    }
    if (stored === 'light' || stored === 'dark' || stored === 'system') {
      if (usePreferences.getState().theme !== stored) {
        usePreferences.getState().setTheme(stored);
      }
    }
  }, []);

  useEffect(() => {
    if (booted.current) return;
    booted.current = true;
    void Promise.resolve(usePreferences.persist.rehydrate()).then(() => {
      let storedTheme: string | null;
      try {
        storedTheme = window.localStorage.getItem(PREFERENCE_KEYS.theme);
      } catch {
        storedTheme = null;
      }
      const theme =
        storedTheme === 'light' || storedTheme === 'dark' || storedTheme === 'system'
          ? storedTheme
          : usePreferences.getState().theme;
      usePreferences.getState().setTheme(theme);
    });
    void Promise.resolve(useAppWindows.persist.rehydrate());
    void Promise.resolve(useTasks.persist.rehydrate())
      .then(() => {
        useTasks.getState().markInterrupted();
        return bootSession();
      })
      .then(() => {
        if (useSession.getState().status === 'authenticated') void reconcileOpenTasks();
      })
      .catch(() => undefined);

    const onExpired = (): void => {
      useSession.getState().setAnonymous();
      clearSessionScopedState();
    };
    window.addEventListener(SESSION_EXPIRED_EVENT, onExpired);
    return () => window.removeEventListener(SESSION_EXPIRED_EVENT, onExpired);
  }, []);

  return (
    <SWRConfig
      value={{
        revalidateOnFocus: false,
        shouldRetryOnError: true,
        keepPreviousData: false,
        onErrorRetry: (error, _key, _config, revalidate, options) => {
          const delay = retryDelayFor(error, options.retryCount);
          if (delay === null) return;
          window.setTimeout(() => {
            void revalidate({ retryCount: options.retryCount + 1 });
          }, delay);
        },
      }}
    >
      <InternationalizationProvider locale={locale} messages={locale === 'zh-CN' ? { 'zh-CN': zhCN } : undefined}>
        <Theme theme={themes[defaultThemeSlug]} mode={mode}>
          <AppLinkProvider>
            <LayerProvider toast={{ position: 'bottomEnd' }}>
              <BootstrapPrefixSync />
              <QueryNavigationBridge />
              {children}
            </LayerProvider>
          </AppLinkProvider>
        </Theme>
      </InternationalizationProvider>
    </SWRConfig>
  );
}
