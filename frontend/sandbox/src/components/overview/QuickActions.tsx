'use client';

import { useTranslations } from 'next-intl';
import type { ComponentType, SVGProps } from 'react';
import { ArrowRight, Download, LayoutGrid, RotateCcw, ShieldCheck } from 'lucide-react';
import { Card } from '@astryxdesign/core/Card';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { VStack } from '@astryxdesign/core/VStack';
import { Text } from '@astryxdesign/core/Text';
import { Heading } from '@astryxdesign/core/Heading';
import { Icon } from '@astryxdesign/core/Icon';
import { List, ListItem } from '@astryxdesign/core/List';
import { consoleHref } from '@/lib/api/base';
import { goToQueryUrl } from '@/lib/query';
import { useAdminBase } from '@/lib/location';
import { useSession } from '@/stores/session';

/** 快捷操作面板属性。 */
export interface QuickActionsProps {
  /** 当前语言。 */
  locale: string;
}

/** 单条快捷操作属性。 */
export interface ActionRowProps {
  /** 行首图标。 */
  icon: ComponentType<SVGProps<SVGSVGElement>>;
  /** 动作名称。 */
  title: string;
  /** 动作说明。 */
  description: string;
  /** 点击整行时执行的动作。 */
  onAction: () => void;
}

/** 一条快捷操作：整行可点击，行尾箭头提示可进入。 */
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

/**
 * 快捷操作
 *
 * 按权限给出安装、打开插件工作区与重启宿主三个入口。
 * 重启沿用运行页的 `action=restart` 确认入口，不在本页直接执行。
 */
export function QuickActions({ locale }: QuickActionsProps) {
  const t = useTranslations('overview');
  const runtimeT = useTranslations('runtime');
  const base = useAdminBase(locale);
  const account = useSession((state) => state.account);
  const canInstall = account?.capabilities.pluginsInstall === true;
  const canPlugins = account?.capabilities.pluginsView === true;
  const canRestart = account?.capabilities.hostRestart === true;
  const hasActions = canInstall || canPlugins || canRestart;

  return (
    <Card padding={5}>
      <VStack gap={3}>
        <VStack gap={1}>
          <Heading level={2}>{t('quickActionsTitle')}</Heading>
          <Text type="supporting" color="secondary">{t('quickActionsDescription')}</Text>
        </VStack>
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
                title={t('openPlugins')}
                description={t('openPluginsDescription')}
                onAction={() => goToQueryUrl(consoleHref(base, locale, 'plugins'))}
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
      </VStack>
    </Card>
  );
}
