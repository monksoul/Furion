'use client';

import { useTranslations } from 'next-intl';
import type { ComponentType, SVGProps } from 'react';
import { ArrowRight, Cpu, Download, LayoutGrid, RotateCcw, ShieldCheck } from 'lucide-react';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Icon } from '@astryxdesign/core/Icon';
import { List, ListItem } from '@astryxdesign/core/List';
import { consoleHref } from '@/lib/api/base';
import { goToQueryUrl } from '@/lib/query';
import { useAdminBase } from '@/lib/location';
import { useSession } from '@/stores/session';
import { PageSection } from '@/components/common/PageSection';

/** 快捷操作面板属性 */
export interface QuickActionsProps {
  /** 当前语言 */
  locale: string;
}

/** 单条快捷操作属性 */
export interface ActionRowProps {
  /** 行首图标 */
  icon: ComponentType<SVGProps<SVGSVGElement>>;
  /** 动作名称 */
  title: string;
  /** 动作描述 */
  description: string;
  /** 点击整行时执行的动作 */
  onAction: () => void;
}

/** 一条快捷操作 */
function ActionRow({ icon, title, description, onAction }: ActionRowProps) {
  return (
    <ListItem
      startContent={<Icon icon={icon} size="sm" color="accent" />}
      label={title}
      description={description}
      endContent={<Icon icon={ArrowRight} size="sm" color="secondary" />}
      onClick={onAction}
    />
  );
}

/** 快捷操作面板 */
export function QuickActions({ locale }: QuickActionsProps) {
  const t = useTranslations('overview');
  const common = useTranslations('common');
  const runtimeT = useTranslations('runtime');
  const base = useAdminBase(locale);
  const account = useSession((state) => state.account);
  const canInstall = account?.capabilities.pluginsInstall === true;
  const canPlugins = account?.capabilities.pluginsView === true;
  const canRestart = account?.capabilities.hostRestart === true;
  const canMonitor = account?.capabilities.hostView === true;
  const hasActions = canInstall || canPlugins || canRestart || canMonitor;

  return (
    <PageSection title={t('quickActionsTitle')} description={t('quickActionsDescription')}>
      {hasActions ? (
        <List hasDividers density="compact">
          {canInstall ? (
            <ActionRow
              icon={Download}
              title={t('installPlugin')}
              description={t('installDescription')}
              onAction={() => goToQueryUrl(consoleHref(base, locale, 'plugins?view=install'))}
            />
          ) : null}
          {canPlugins ? (
            <ActionRow
              icon={LayoutGrid}
              title={common('openPlugins')}
              description={t('openPluginsDescription')}
              onAction={() => goToQueryUrl(consoleHref(base, locale, 'plugins'))}
            />
          ) : null}
          {canMonitor ? (
            <ActionRow
              icon={Cpu}
              title={t('systemResources')}
              description={t('systemResourcesDescription')}
              onAction={() => goToQueryUrl(consoleHref(base, locale, 'runtime?view=monitor'))}
            />
          ) : null}
          {canRestart ? (
            <ActionRow
              icon={RotateCcw}
              title={runtimeT('restart')}
              description={t('restartDescription')}
              onAction={() => goToQueryUrl(consoleHref(base, locale, 'runtime?view=host&action=restart'))}
            />
          ) : null}
        </List>
      ) : (
        <EmptyState
          title={t('quickActionsEmpty')}
          description={t('quickActionsEmptyDescription')}
          icon={<Icon icon={ShieldCheck} size="lg" color="secondary" />}
          isCompact
        />
      )}
    </PageSection>
  );
}
