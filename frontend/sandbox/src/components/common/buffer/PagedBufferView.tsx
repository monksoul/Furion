'use client';

import type { ReactNode } from 'react';
import { RefreshCw } from 'lucide-react';
import { VStack } from '@astryxdesign/core/VStack';
import { Toolbar } from '@astryxdesign/core/Toolbar';
import { IconButton } from '@astryxdesign/core/IconButton';
import { Icon } from '@astryxdesign/core/Icon';
import { AsyncSection } from '@/components/common/AsyncSection';
import { LoadingSection } from '@/components/common/LoadingSection';

/** 分页缓冲的刷新按钮状态。 */
export interface PagedBufferRefresh {
  /** 刷新按钮的可访问名。 */
  label: string;
  /** 刷新请求是否进行中。 */
  isRefreshing: boolean;
  /** 触发一次刷新。 */
  onRefresh: () => void;
}

/** 分页缓冲的单一数据区四态输入。 */
export interface PagedBufferStatus {
  /** 是否处于首屏加载。 */
  isLoading: boolean;
  /** 是否在已有数据上后台刷新。 */
  isValidating: boolean;
  /** 当前错误。 */
  error: unknown;
  /** 是否已经有数据。 */
  hasData: boolean;
  /** 当前页是否为空。 */
  isEmpty: boolean;
  /** 重试回调。 */
  onRetry: () => void;
}

/** 分页缓冲视图属性。 */
export interface PagedBufferViewProps {
  /** 工具栏可访问名。 */
  title: string;
  /** 工具栏起始区的筛选控件。 */
  filters: ReactNode;
  /** 刷新按钮状态与动作。 */
  refresh: PagedBufferRefresh;
  /** 数据区四态。 */
  status: PagedBufferStatus;
  /** 空数据占位，与错误态分开。 */
  empty: ReactNode;
  /** 有数据时的表格或列表。 */
  children: ReactNode;
}

/**
 * 事件与日志共用的分页缓冲骨架
 *
 * 工具栏承载筛选与刷新，表格、分页与详情由调用方提供；
 * 首屏加载、错误、空态与后台刷新提示统一交给 AsyncSection。
 */
export function PagedBufferView({ title, filters, refresh, status, empty, children }: PagedBufferViewProps) {
  return (
    <VStack gap={3} width="100%">
      <Toolbar
        label={title}
        size="sm"
        startContent={filters}
        endContent={
          <IconButton
            label={refresh.label}
            tooltip={refresh.label}
            variant="ghost"
            size="sm"
            isLoading={refresh.isRefreshing}
            icon={<Icon icon={RefreshCw} size="sm" />}
            onClick={refresh.onRefresh}
          />
        }
      />
      <AsyncSection
        isLoading={status.isLoading}
        isValidating={status.isValidating}
        error={status.error}
        hasData={status.hasData}
        isEmpty={status.isEmpty}
        onRetry={status.onRetry}
        skeleton={<LoadingSection rows={8} compact />}
        empty={empty}
      >
        {children}
      </AsyncSection>
    </VStack>
  );
}
