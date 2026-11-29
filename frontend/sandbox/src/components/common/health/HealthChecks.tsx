'use client';

import type { ReactNode } from 'react';
import { useTranslations } from 'next-intl';
import { HStack } from '@astryxdesign/core/HStack';
import { List, ListItem } from '@astryxdesign/core/List';
import { Table, pixel } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { Token } from '@astryxdesign/core/Token';
import { VStack } from '@astryxdesign/core/VStack';
import { formatDuration } from '@/lib/format';
import { healthDotTone } from '@/lib/status-tone';
import { useHealthLabel } from '@/hooks/use-health-label';
import { AsyncSection } from '@/components/common/AsyncSection';
import { LoadingSection } from '@/components/common/LoadingSection';
import { StatusLabel } from '@/components/common/StatusLabel';

/** 健康检查项：宿主检查与插件检查的公共字段。 */
export type HealthCheckItem = {
  /** 检查项名称。 */
  name: string;
  /** 检查项状态，原样来自宿主。 */
  status: string;
  /** 检查项说明；没有时为 null。 */
  description?: string | null;
  /** 检查耗时，单位毫秒。 */
  durationMs: number;
  /** 是否内核检查；省略时不显示来源标记。 */
  kernel?: boolean;
};

/** 健康检查表格的列名。 */
export interface HealthCheckColumnLabels {
  /** 检查项名称列。 */
  name: string;
  /** 检查状态列。 */
  status: string;
  /** 检查说明列。 */
  description: string;
  /** 检查耗时列。 */
  duration: string;
}

/** 列表项的检查来源标记文案。 */
export interface HealthCheckSourceLabels {
  /** 内核检查的标记。 */
  kernel: string;
  /** 插件检查的标记。 */
  plugin: string;
}

/** 健康检查渲染属性。 */
export interface HealthChecksProps {
  /** 渲染变体：列表用于页面分区，表格用于对话框。 */
  variant: 'list' | 'table';
  /** 整体健康状态；省略时不显示状态行。 */
  status?: string;
  /** 状态行左侧的字段名；省略时只显示状态标签。 */
  statusLabel?: string;
  /** 状态行右侧的附加信息，例如总耗时或检查时间。 */
  meta?: ReactNode;
  /** 检查项。 */
  checks: readonly HealthCheckItem[];
  /** 格式化耗时使用的语言。 */
  locale: string;
  /** 没有检查项时的内容。 */
  empty: ReactNode;
  /** 当前错误；没有错误时不传。 */
  error?: unknown;
  /** 重试动作；省略时不显示重试按钮。 */
  onRetry?: () => void;
  /** 是否首屏加载。 */
  isLoading?: boolean;
  /** 是否在已有数据上后台刷新。 */
  isValidating?: boolean;
  /** 是否已有可用数据；默认按 status 是否存在判断。 */
  hasData?: boolean;
  /** 数据是否为空；默认按检查项数量判断。 */
  isEmpty?: boolean;
  /** 首屏骨架行数，默认 3。 */
  loadingRows?: number;
  /** 表格列名；table 变体需要提供。 */
  columnLabels?: HealthCheckColumnLabels;
  /** 列表项来源标记文案；省略时不显示来源。 */
  sourceLabels?: HealthCheckSourceLabels;
}

/**
 * 健康检查
 *
 * 统一宿主检查与插件检查的状态行、检查项与加载/错误/空态。
 * 列表变体用于页面分区，表格变体用于对话框；状态始终带文字，色点不单独表意。
 */
export function HealthChecks({
  variant,
  status,
  statusLabel,
  meta,
  checks,
  locale,
  empty,
  error,
  onRetry,
  isLoading = false,
  isValidating = false,
  hasData,
  isEmpty,
  loadingRows = 3,
  columnLabels,
  sourceLabels
}: HealthChecksProps) {
  const common = useTranslations('common');
  const healthLabel = useHealthLabel();
  const hasPayload = hasData ?? status !== undefined;
  const listIsEmpty = isEmpty ?? checks.length === 0;

  return (
    <VStack gap={2}>
      {/* 整体状态放在四态容器之外：没有检查项时也要显示。 */}
      {status !== undefined ? (
        <HStack gap={2} vAlign="center" justify={statusLabel === undefined ? 'start' : 'between'} wrap="wrap">
          <HStack gap={2} vAlign="center">
            {statusLabel !== undefined ? <Text type="label">{statusLabel}</Text> : null}
            <StatusLabel label={healthLabel(status)} tone={healthDotTone(status)} />
          </HStack>
          {meta}
        </HStack>
      ) : null}
      <AsyncSection
        isLoading={isLoading}
        isValidating={isValidating}
        error={error}
        hasData={hasPayload}
        isEmpty={listIsEmpty}
        onRetry={onRetry}
        skeleton={<LoadingSection rows={loadingRows} compact />}
        empty={empty}
      >
        {variant === 'list' ? (
          <List hasDividers density="compact">
            {checks.map((check) => (
              <ListItem
                key={check.name}
                label={check.name}
                description={check.description ?? undefined}
                endContent={
                  <HStack as="span" gap={2} vAlign="center">
                    <StatusLabel label={healthLabel(check.status)} tone={healthDotTone(check.status)} />
                    {sourceLabels !== undefined && check.kernel !== undefined ? (
                      <Token size="sm" label={check.kernel ? sourceLabels.kernel : sourceLabels.plugin} />
                    ) : null}
                    <Text type="supporting" color="secondary" hasTabularNumbers>{formatDuration(check.durationMs, locale)}</Text>
                  </HStack>
                }
              />
            ))}
          </List>
        ) : (
          <Table
            data={[...checks]}
            density="compact"
            columns={[
              {
                key: 'name',
                header: columnLabels?.name ?? '',
                renderCell: (row) => <Text type="body" weight="semibold" maxLines={1}>{String(row.name ?? '')}</Text>
              },
              {
                key: 'status',
                header: columnLabels?.status ?? '',
                width: pixel(120),
                renderCell: (row) => {
                  const checkStatus = String(row.status ?? '');
                  return <StatusLabel label={healthLabel(checkStatus)} tone={healthDotTone(checkStatus)} />;
                }
              },
              {
                key: 'description',
                header: columnLabels?.description ?? '',
                renderCell: (row) => {
                  const description = row.description;
                  return description === null || description === undefined
                    ? <Text type="supporting" color="secondary">{common('none')}</Text>
                    : <Text type="supporting" color="secondary" maxLines={1}>{String(description)}</Text>;
                }
              },
              {
                key: 'durationMs',
                header: columnLabels?.duration ?? '',
                width: pixel(100),
                renderCell: (row) => (
                  <Text type="supporting" color="secondary" hasTabularNumbers>
                    {formatDuration(Number(row.durationMs ?? 0), locale)}
                  </Text>
                )
              }
            ]}
          />
        )}
      </AsyncSection>
    </VStack>
  );
}
