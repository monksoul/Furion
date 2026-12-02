'use client';

import { useEffect, useState } from 'react';
import dynamic from 'next/dynamic';
import { useTranslations } from 'next-intl';
import { AppShell } from '@astryxdesign/core/AppShell';
import { VStack } from '@astryxdesign/core/VStack';
import { HStack } from '@astryxdesign/core/HStack';
import { Center } from '@astryxdesign/core/Center';
import { Spinner } from '@astryxdesign/core/Spinner';
import { Text } from '@astryxdesign/core/Text';
import { Button } from '@astryxdesign/core/Button';
import { Banner } from '@astryxdesign/core/Banner';
import { consoleHref } from '@/lib/api/base';
import type { AppLocale } from '@/lib/constants';
import { useLocation } from '@/lib/location';
import { useAdminBase } from '@/lib/location';
import { bootSession } from '@/lib/auth/boot';
import { useSession } from '@/stores/session';
import { useUi } from '@/stores/ui';
import { GlobalRail } from '@/components/shell/GlobalRail';
import { CommandBar } from '@/components/shell/CommandBar';
import { MustChangePasswordGate } from '@/components/account/MustChangePasswordGate';
import { useKeyboardShortcuts } from '@/hooks/use-keyboard-shortcuts';

const CommandPaletteHost = dynamic(
  () => import('@/components/shell/CommandPaletteHost').then((module) => module.CommandPaletteHost),
  { ssr: false }
);
const TaskTray = dynamic(
  () => import('@/components/shell/TaskTray').then((module) => module.TaskTray),
  { ssr: false }
);
const AttentionDrawer = dynamic(
  () => import('@/components/shell/AttentionDrawer').then((module) => module.AttentionDrawer),
  { ssr: false }
);
const ShortcutsDialog = dynamic(
  () => import('@/components/shell/ShortcutsDialog').then((module) => module.ShortcutsDialog),
  { ssr: false }
);

/** 控制台外壳属性 */
interface ConsoleShellProps {
  /** 当前语言 */
  locale: AppLocale;
  /** 工作区页面内容 */
  children: React.ReactNode;
}

/** 会话恢复期间的加载界面 */
function BootSurface() {
  const t = useTranslations('common');
  const app = useTranslations('app');
  return (
    <Center width="100%" height="100dvh">
      <VStack gap={3} hAlign="center" align="center">
        <Spinner size="lg" label={t('loading')} />
        <Text type="supporting" color="secondary">{app('name')}</Text>
      </VStack>
    </Center>
  );
}

/** 控制台外壳，按会话状态显示加载、错误提示或页面框架 */
export function ConsoleShell({ locale, children }: ConsoleShellProps) {
  const t = useTranslations('auth');
  const common = useTranslations('common');
  const status = useSession((state) => state.status);
  const mustChangePassword = useSession((state) => state.account?.mustChangePassword === true);
  const managingBlocked = useSession((state) => state.account?.managingBlocked === true);
  const base = useAdminBase(locale);
  const location = useLocation();
  const loginUrl = consoleHref(base, locale, 'login');
  const paletteOpen = useUi((state) => state.paletteOpen);
  const taskTrayOpen = useUi((state) => state.taskTrayOpen);
  const attentionOpen = useUi((state) => state.attentionOpen);
  const shortcutsOpen = useUi((state) => state.shortcutsOpen);
  const [mounted, setMounted] = useState({ palette: false, tasks: false, attention: false, shortcuts: false });
  useKeyboardShortcuts({ locale });

  useEffect(() => {
    setMounted((previous) => {
      const next = {
        palette: previous.palette || paletteOpen,
        tasks: previous.tasks || taskTrayOpen,
        attention: previous.attention || attentionOpen,
        shortcuts: previous.shortcuts || shortcutsOpen
      };
      return next.palette === previous.palette
        && next.tasks === previous.tasks
        && next.attention === previous.attention
        && next.shortcuts === previous.shortcuts
        ? previous
        : next;
    });
  }, [attentionOpen, paletteOpen, shortcutsOpen, taskTrayOpen]);

  useEffect(() => {
    if (status !== 'anonymous') return;
    const returnTo = location.length > 0 ? location : window.location.pathname + window.location.search;
    window.location.replace(loginUrl + '?returnTo=' + encodeURIComponent(returnTo));
  }, [loginUrl, location, status]);

  if (status === 'booting' || status === 'anonymous') {
    return <BootSurface />;
  }

  if (status === 'unavailable') {
    return (
      <Center width="100%" height="100dvh" padding={4}>
        <VStack gap={3} width="100%" maxWidth={560}>
          <Banner
            role="alert"
            status="error"
            title={t('serviceUnavailable')}
            description={t('subtitle')}
            endContent={
              <HStack gap={2}>
                <Button label={t('signIn')} variant="secondary" onClick={() => window.location.assign(loginUrl)} />
                <Button label={common('retry')} onClick={() => void bootSession(true)} />
              </HStack>
            }
          />
        </VStack>
      </Center>
    );
  }

  if (mustChangePassword || managingBlocked) {
    return <MustChangePasswordGate locale={locale} />;
  }

  return (
    <>
      <AppShell
        variant="elevated"
        sideNav={<GlobalRail locale={locale} />}
        topNav={<CommandBar locale={locale} />}
        // 静态导出时默认桌面布局
        mobileNav={{ defaultIsMobile: false }}
      >
        {children}
      </AppShell>
      {mounted.palette ? <CommandPaletteHost locale={locale} /> : null}
      {mounted.tasks ? <TaskTray locale={locale} /> : null}
      {mounted.attention ? <AttentionDrawer locale={locale} /> : null}
      {mounted.shortcuts ? <ShortcutsDialog /> : null}
    </>
  );
}
