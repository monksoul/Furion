'use client';

import { useEffect, useLayoutEffect, useRef } from 'react';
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
import { bootSession } from '@/lib/auth/boot';
import { usePreferences, type ThemeMode } from '@/stores/preferences';
import { PREFERENCE_KEYS } from '@/lib/constants';
import { useTasks } from '@/stores/tasks';
import { useSession } from '@/stores/session';
import { AppLinkProvider } from '@/components/providers/AppLinkProvider';
import { reconcileOpenTasks } from '@/features/tasks/task-reconciliation';

/**
 * 登录后同步宿主公布的 apiPrefix
 *
 * `/frontend` 需要认证与 `plugins.view` 权限，缺权限时不发这次注定 403 的请求。
 * 拿到载荷之前使用路径推导前缀，拿到之后以载荷为准；该请求与
 * `/frontend` 共享 SWR 键，总览等页面不会重复请求。
 */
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

/** 应用运行时属性。 */
interface AppProvidersProps {
  /** 当前语言。 */
  locale: AppLocale;
  /** 受外壳包裹的页面内容。 */
  children: React.ReactNode;
}

/** 每个控制台页面共享的客户端运行时：主题、SWR、偏好、任务与会话。 */
export function AppProviders({ locale, children }: AppProvidersProps) {
  setRequestCulture(locale);
  const booted = useRef(false);
  const mode: ThemeMode = usePreferences((state) => state.theme);

  /*
   * 首屏 data-theme 由 THEME_INIT_SCRIPT 写入，根 Theme 挂载时先按 system 处理。
   * 首帧绘制前必须把已保存的模式交回 store，否则深色偏好会闪一帧浅色。
   */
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
      const theme = storedTheme === 'light' || storedTheme === 'dark' || storedTheme === 'system'
        ? storedTheme
        : usePreferences.getState().theme;
      usePreferences.getState().setTheme(theme);
    });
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
        }
      }}
    >
      <InternationalizationProvider locale={locale} messages={locale === 'zh-CN' ? { 'zh-CN': zhCN } : undefined}>
        <Theme theme={themes[defaultThemeSlug]} mode={mode}>
          <AppLinkProvider>
            <LayerProvider>
              <BootstrapPrefixSync />
              {children}
            </LayerProvider>
          </AppLinkProvider>
        </Theme>
      </InternationalizationProvider>
    </SWRConfig>
  );
}
