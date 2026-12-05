'use client';

import { useCallback, useEffect, useMemo, useState } from 'react';
import { useRouter } from 'next/navigation';
import { useTranslations } from 'next-intl';
import { CommandPalette } from '@astryxdesign/core/CommandPalette';
import { VStack } from '@astryxdesign/core/VStack';
import { Icon } from '@astryxdesign/core/Icon';
import { Text } from '@astryxdesign/core/Text';
import { consoleHref } from '@/lib/api/base';
import type { AppLocale } from '@/lib/constants';
import { goToQueryUrl, useQueryParams } from '@/lib/query';
import { useAdminBase } from '@/lib/location';
import { usePlugins } from '@/lib/api/hooks';
import { switchLocale } from '@/lib/locale-switch';
import { useSession } from '@/stores/session';
import { usePreferences } from '@/stores/preferences';
import { useUi } from '@/stores/ui';
import { useFullRefresh } from '@/components/shell/use-full-refresh';
import {
  buildCommands,
  paletteIcon,
  type CommandActions,
  type CommandPermissions,
} from '@/components/shell/command-palette/commands';
import {
  createCommandSource,
  orderCommands,
  RECENT_ID_PREFIX,
} from '@/components/shell/command-palette/command-source';
import { readRecentCommands, rememberCommand, writeRecentCommands } from '@/components/shell/command-palette/recent';

/** 命令面板属性 */
interface CommandPaletteHostProps {
  /** 当前语言 */
  locale: AppLocale;
}

/** 命令面板 */
export function CommandPaletteHost({ locale }: CommandPaletteHostProps) {
  const t = useTranslations('command');
  const nav = useTranslations('rail');
  const runtimeT = useTranslations('runtime');
  const base = useAdminBase(locale);
  const router = useRouter();
  const account = useSession((state) => state.account);
  const open = useUi((state) => state.paletteOpen);
  const setOpen = useUi((state) => state.setPaletteOpen);
  const setShortcutsOpen = useUi((state) => state.setShortcutsOpen);
  const setTheme = usePreferences((state) => state.setTheme);
  const { refreshAll } = useFullRefresh();
  const params = useQueryParams();
  const selectedId = params.get('id');
  const [recent, setRecent] = useState<string[]>([]);

  const permissions = useMemo<CommandPermissions>(
    () => ({
      pluginsView: account?.capabilities.pluginsView === true,
      pluginsInstall: account?.capabilities.pluginsInstall === true,
      pluginsEnable: account?.capabilities.pluginsEnable === true,
      pluginsDisable: account?.capabilities.pluginsDisable === true,
      pluginsReload: account?.capabilities.pluginsReload === true,
      pluginsUninstall: account?.capabilities.pluginsUninstall === true,
      settingsView: account?.capabilities.settingsView === true,
      hostRestart: account?.capabilities.hostRestart === true,
      observabilityView: account?.capabilities.observabilityView === true,
    }),
    [account],
  );

  const plugins = usePlugins(permissions.pluginsView);

  useEffect(() => {
    setRecent(readRecentCommands());
  }, []);

  const go = useCallback(
    (path: string) => {
      const href = consoleHref(base, locale, path);
      if (path.includes('?')) goToQueryUrl(href);
      else router.push(href);
    },
    [base, locale, router],
  );

  const actions = useMemo<CommandActions>(
    () => ({
      go,
      toggleTheme: () => {
        const current = usePreferences.getState().theme;
        setTheme(current === 'light' ? 'dark' : current === 'dark' ? 'system' : 'light');
      },
      switchLanguage: () => switchLocale(locale),
      refreshAll,
      openShortcuts: () => setShortcutsOpen(true),
    }),
    [go, locale, refreshAll, setShortcutsOpen, setTheme],
  );

  const commands = useMemo(
    () =>
      buildCommands({
        t,
        nav,
        runtimeT,
        permissions,
        plugins: plugins.data?.items ?? [],
        selectedId,
        actions,
      }),
    [actions, nav, permissions, plugins.data?.items, runtimeT, selectedId, t],
  );

  const commandById = useMemo(() => new Map(commands.map((command) => [command.id, command])), [commands]);

  const ordered = useMemo(
    () => orderCommands(commands, recent, [t('navigate'), t('inspect'), t('act'), nav('help')]),
    [commands, nav, recent, t],
  );

  const source = useMemo(
    () => createCommandSource({ ordered, commandById, recent, recentGroup: t('recent') }),
    [commandById, ordered, recent, t],
  );

  const runCommand = useCallback(
    (value: string) => {
      const id = value.startsWith(RECENT_ID_PREFIX) ? value.slice(RECENT_ID_PREFIX.length) : value;
      const command = commandById.get(id);
      if (command === undefined) return;
      setRecent((current) => {
        const next = rememberCommand(current, id);
        writeRecentCommands(next);
        return next;
      });
      setOpen(false);
      command.auxiliaryData?.run();
    },
    [commandById, setOpen],
  );

  return (
    <CommandPalette
      isOpen={open}
      onOpenChange={setOpen}
      label={t('title')}
      searchSource={source}
      onValueChange={runCommand}
      emptySearchText={t('noResults')}
      emptyBootstrapText={t('empty')}
      renderItem={(item) => {
        const data = item.auxiliaryData;
        const Glyph = paletteIcon(data?.icon ?? 'navigate');
        return (
          <>
            <Icon icon={Glyph} size="sm" />
            <VStack gap={0.5}>
              <Text type="body">{item.label}</Text>
              {data?.description !== undefined ? (
                <Text type="supporting" color="secondary">
                  {data.description}
                </Text>
              ) : null}
            </VStack>
          </>
        );
      }}
    />
  );
}
