'use client';

import { useTranslations } from 'next-intl';
import { FolderPlus, PackageSearch, PowerOff, RefreshCw, SearchX, Settings2 } from 'lucide-react';
import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { IconButton } from '@astryxdesign/core/IconButton';
import { Section } from '@astryxdesign/core/Section';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { useDesktop } from '@/lib/media';
import type { ApiError } from '@/lib/errors';
import type { FeedVersionActionPlan } from '@/lib/plugins/feed-package-actions';
import type { FeedPackage, FeedSource } from '@/lib/api/schemas';
import { AsyncSection } from '@/components/common/AsyncSection';
import { LoadingSection } from '@/components/common/LoadingSection';
import { FeedPackagesList, FeedPackagesTable } from '@/components/plugins/FeedPackagesTable';
import { FeedSourcesToolbar } from '@/components/plugins/FeedSourcesToolbar';

/** 源查询状态 */
export interface FeedSourcesQueryState {
  /** 全部源 */
  rows: FeedSource[];
  /** 启用的源 */
  enabled: FeedSource[];
  /** 是否加载中 */
  isLoading: boolean;
  /** 是否正在刷新 */
  isValidating: boolean;
  /** 加载错误 */
  error: ApiError | undefined;
  /** 是否有数据 */
  hasData: boolean;
  /** 重试 */
  onRetry: () => void;
}

/** 包查询状态 */
export interface FeedPackagesQueryState {
  /** 搜索结果 */
  rows: FeedPackage[];
  /** 是否加载中 */
  isLoading: boolean;
  /** 是否正在刷新 */
  isValidating: boolean;
  /** 加载错误 */
  error: ApiError | undefined;
  /** 是否有数据 */
  hasData: boolean;
  /** 重试 */
  onRetry: () => void;
}

/** 源面板权限 */
export interface FeedSourcesPermissions {
  /** 能否管理源 */
  canManage: boolean;
  /** 能否安装 */
  canInstall: boolean;
  /** 能否升级 */
  canUpgrade: boolean;
  /** 能否信任未签名包与系统插件 */
  canTrust: boolean;
}

/** 源面板筛选 */
export interface FeedSourcesFilters {
  /** 搜索词 */
  query: string;
  /** 当前源过滤 */
  activeSourceId: string | null;
  /** 搜索词变化回调 */
  onQueryChange: (query: string) => void;
  /** 源过滤变化回调 */
  onSourceChange: (sourceId: string) => void;
}

/** 源面板动作 */
export interface FeedSourcesActions {
  /** 刷新全部 */
  onRefreshAll: () => void;
  /** 打开源管理 */
  onManage: () => void;
  /** 打开包详情 */
  onSelect: (item: FeedPackage) => void;
  /** 执行包动作 */
  onAction: (item: FeedPackage, version: string, plan: FeedVersionActionPlan) => void;
  /** 正在处理的版本键 */
  busyKey: string | null;
}

/** 源面板属性 */
export interface FeedSourcesPanelProps {
  /** 源查询状态 */
  sources: FeedSourcesQueryState;
  /** 包查询状态 */
  packages: FeedPackagesQueryState;
  /** 权限 */
  permissions: FeedSourcesPermissions;
  /** 筛选 */
  filters: FeedSourcesFilters;
  /** 动作 */
  actions: FeedSourcesActions;
}

/** 插件包源主面板 */
export function FeedSourcesPanel({ sources, packages, permissions, filters, actions }: FeedSourcesPanelProps) {
  const t = useTranslations('plugins.sources');
  const common = useTranslations('common');
  const desktop = useDesktop();
  const { canManage, canInstall, canUpgrade, canTrust } = permissions;
  const hasFilter = filters.query.length > 0 || filters.activeSourceId !== null;
  const resultCount = packages.hasData ? (
    <Text type="supporting" color="secondary">
      {t('resultCount', { count: packages.rows.length })}
    </Text>
  ) : null;
  const packageEmpty = hasFilter ? (
    <EmptyState
      title={t('noResults')}
      description={t('noResultsDescription')}
      icon={<Icon icon={SearchX} size="lg" color="secondary" />}
      isCompact
    />
  ) : (
    <EmptyState
      title={t('noAvailablePackages')}
      description={t('noAvailablePackagesDescription')}
      icon={<Icon icon={PackageSearch} size="lg" color="secondary" />}
      isCompact
    />
  );

  return (
    <Section variant="transparent" padding={4}>
      <VStack gap={3} width="100%">
        <HStack gap={3} justify="between" vAlign="center" wrap="wrap" width="100%">
          <HStack gap={2} vAlign="center" wrap="wrap">
            <Text type="supporting" color="secondary">
              {t('description')}
            </Text>
            {sources.hasData ? (
              <Badge variant="neutral" label={t('sourceCount', { count: sources.rows.length })} />
            ) : null}
            {resultCount}
          </HStack>
          <HStack gap={2} vAlign="center">
            <IconButton
              label={common('refresh')}
              tooltip={common('refresh')}
              variant="ghost"
              size="sm"
              isLoading={sources.isValidating}
              icon={<Icon icon={RefreshCw} size="sm" />}
              onClick={actions.onRefreshAll}
            />
            {canManage ? (
              <Button
                label={t('manage')}
                variant="primary"
                icon={<Icon icon={Settings2} size="sm" />}
                onClick={actions.onManage}
              />
            ) : null}
          </HStack>
        </HStack>
        <AsyncSection
          isLoading={sources.isLoading}
          isValidating={sources.isValidating}
          error={sources.error}
          hasData={sources.hasData}
          isEmpty={sources.rows.length === 0}
          onRetry={sources.onRetry}
          skeleton={<LoadingSection rows={4} compact />}
          empty={
            <EmptyState
              title={t('empty')}
              description={canManage ? t('emptyDescription') : t('emptyDescriptionReadOnly')}
              icon={<Icon icon={FolderPlus} size="lg" color="secondary" />}
              isCompact
            />
          }
        >
          <VStack gap={3} width="100%">
            {sources.enabled.length === 0 ? (
              <EmptyState
                title={t('noEnabledSources')}
                description={t('noEnabledSourcesDescription')}
                icon={<Icon icon={PowerOff} size="lg" color="secondary" />}
                isCompact
              />
            ) : (
              <VStack gap={3} width="100%">
                <FeedSourcesToolbar
                  enabledSources={sources.enabled}
                  activeSourceId={filters.activeSourceId}
                  canTrust={canTrust}
                  canInstall={canInstall}
                  canUpgrade={canUpgrade}
                  onQueryChange={filters.onQueryChange}
                  onSourceChange={filters.onSourceChange}
                />
                <AsyncSection
                  isLoading={packages.isLoading}
                  isValidating={packages.isValidating}
                  error={packages.error}
                  hasData={packages.hasData}
                  isEmpty={packages.rows.length === 0}
                  onRetry={packages.onRetry}
                  skeleton={<LoadingSection rows={5} compact />}
                  empty={packageEmpty}
                >
                  {desktop ? (
                    <FeedPackagesTable
                      packages={packages.rows}
                      canInstall={canInstall}
                      canUpgrade={canUpgrade}
                      busyKey={actions.busyKey}
                      onSelect={actions.onSelect}
                      onAction={actions.onAction}
                    />
                  ) : (
                    <FeedPackagesList
                      packages={packages.rows}
                      canInstall={canInstall}
                      canUpgrade={canUpgrade}
                      busyKey={actions.busyKey}
                      onSelect={actions.onSelect}
                      onAction={actions.onAction}
                    />
                  )}
                </AsyncSection>
              </VStack>
            )}
          </VStack>
        </AsyncSection>
      </VStack>
    </Section>
  );
}
