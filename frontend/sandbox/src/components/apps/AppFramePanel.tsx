'use client';

import { useEffect, useRef, useState } from 'react';
import { useTranslations } from 'next-intl';
import { AppWindow } from 'lucide-react';
import { Button } from '@astryxdesign/core/Button';
import { Center } from '@astryxdesign/core/Center';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { LayoutContent } from '@astryxdesign/core/Layout';
import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { APP_FRAME_REFRESH_EVENT, isFrameDenied } from '@/lib/apps';
import { useAppContextBridge } from '@/hooks/use-app-context-bridge';
import type { FurionThemeMode } from '@furion/plugin-sdk';
import type { PluginApp } from '@/lib/apps';

/** iframe 无边框属性 */
const IFRAME_BORDER = { frameBorder: 0 } as const;

/** 嵌入状态 */
type FrameState = 'checking' | 'allowed' | 'blocked' | 'failed';

/** 应用内嵌面板属性 */
export interface AppFramePanelProps {
  /** 当前应用 */
  app: PluginApp;
  /** 当前语言 */
  locale: string;
  /** 当前主题 */
  theme: FurionThemeMode;
  /** 清除选择 */
  onClearSelection: () => void;
}

/** 应用内嵌面板 */
export function AppFramePanel({ app, locale, theme, onClearSelection }: AppFramePanelProps) {
  const t = useTranslations('apps');
  const common = useTranslations('common');
  const appUrl = app.url;
  const [frameState, setFrameState] = useState<FrameState>('checking');
  const [frameStatus, setFrameStatus] = useState<number | null>(null);
  const [reloadKey, setReloadKey] = useState(0);
  const [loadedUrl, setLoadedUrl] = useState<string | null>(null);
  const iframeRef = useRef<HTMLIFrameElement | null>(null);
  const iframeLoaded = loadedUrl === appUrl;
  const showProgress = frameState === 'checking' || !iframeLoaded;
  useAppContextBridge({ iframeRef, appUrl, locale, theme });

  useEffect(() => {
    const handleRefresh = (): void => setReloadKey((value) => value + 1);
    window.addEventListener(APP_FRAME_REFRESH_EVENT, handleRefresh);
    return () => window.removeEventListener(APP_FRAME_REFRESH_EVENT, handleRefresh);
  }, []);

  useEffect(() => {
    setFrameState('checking');
    setFrameStatus(null);
    setLoadedUrl(null);
    if (!appUrl.startsWith('/')) {
      setFrameState('allowed');
      return;
    }
    let cancelled = false;
    void fetch(appUrl, { credentials: 'same-origin', redirect: 'follow' })
      .then((response) => {
        if (cancelled) return;
        if (!response.ok) {
          setFrameStatus(response.status);
          setFrameState('failed');
          return;
        }
        setFrameState(isFrameDenied(response.headers) ? 'blocked' : 'allowed');
      })
      .catch(() => {
        if (!cancelled) setFrameState('failed');
      });
    return () => {
      cancelled = true;
    };
  }, [appUrl, reloadKey]);

  if (frameState === 'blocked') {
    return (
      <LayoutContent padding={4} isScrollable={false}>
        <EmptyState
          title={t('frameBlockedTitle')}
          description={t('frameBlockedDescription')}
          icon={<Icon icon={AppWindow} size="lg" color="secondary" />}
          actions={
            <HStack gap={2} vAlign="center" wrap="wrap">
              <Button label={t('clearSelection')} variant="secondary" onClick={onClearSelection} />
              <Link href={appUrl} isExternalLink newTabLabel={common('openInNewTab')}>
                {common('openInNewTab')}
              </Link>
            </HStack>
          }
          isCompact
        />
      </LayoutContent>
    );
  }

  if (frameState === 'failed') {
    return (
      <LayoutContent padding={4} isScrollable={false}>
        <EmptyState
          title={t('frameErrorTitle')}
          description={frameStatus !== null ? t('frameHttpError', { status: frameStatus }) : t('frameNetworkError')}
          icon={<Icon icon={AppWindow} size="lg" color="secondary" />}
          actions={
            <HStack gap={2} vAlign="center" wrap="wrap">
              <Button label={common('retry')} variant="primary" onClick={() => setReloadKey((value) => value + 1)} />
              <Button label={t('clearSelection')} variant="secondary" onClick={onClearSelection} />
            </HStack>
          }
          isCompact
        />
      </LayoutContent>
    );
  }

  return (
    <LayoutContent padding={0} isScrollable={false} label={app.name}>
      <VStack width="100%" height="100%">
        {showProgress ? (
          <Center width="100%" height="100%">
            <VStack gap={3} hAlign="center" align="center">
              <Spinner size="lg" label={common('loading')} />
              <Text type="supporting" color="secondary">
                {app.name}
              </Text>
            </VStack>
          </Center>
        ) : null}
        <iframe
          ref={iframeRef}
          key={app.pluginId + ':' + reloadKey}
          hidden={showProgress}
          loading="eager"
          src={appUrl}
          title={app.name}
          width="100%"
          height="100%"
          onLoad={() => setLoadedUrl(appUrl)}
          {...IFRAME_BORDER}
        />
      </VStack>
    </LayoutContent>
  );
}
