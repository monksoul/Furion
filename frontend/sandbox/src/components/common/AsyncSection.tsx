'use client';

import type { ReactNode } from 'react';
import { ErrorState } from '@/components/common/ErrorState';
import { LoadingSection } from '@/components/common/LoadingSection';
import { RefreshIndicator } from '@/components/common/RefreshIndicator';
import { usePageRefresh } from '@/components/common/PageRefreshContext';

/** 数据区域四态属性 */
export interface AsyncSectionProps {
  /** 是否处于首屏加载 */
  isLoading: boolean;
  /** 是否在已有数据上后台刷新 */
  isValidating: boolean;
  /** 当前错误 */
  error: unknown;
  /** 是否已经有数据 */
  hasData: boolean;
  /** 数据是否为空 */
  isEmpty?: boolean;
  /** 重试回调 */
  onRetry?: () => void;
  /** 首屏加载占位 */
  skeleton?: ReactNode;
  /** 空数据占位 */
  empty?: ReactNode;
  /** 有数据时的正文 */
  children: ReactNode;
}

/** 数据区域容器 */
export function AsyncSection({
  isLoading,
  isValidating,
  error,
  hasData,
  isEmpty = false,
  onRetry,
  skeleton,
  empty,
  children,
}: AsyncSectionProps) {
  const insidePageLayout = usePageRefresh(isValidating);
  if (isLoading && !hasData) {
    return <>{skeleton ?? <LoadingSection />}</>;
  }
  if (error !== undefined && error !== null && !hasData) {
    return <ErrorState error={error} onRetry={onRetry} />;
  }
  if (!hasData && isEmpty && empty !== undefined) {
    return <>{empty}</>;
  }
  return (
    <>
      {error !== undefined && error !== null ? <ErrorState error={error} onRetry={onRetry} compact /> : null}
      {!insidePageLayout && isValidating && hasData ? <RefreshIndicator /> : null}
      {isEmpty && empty !== undefined ? empty : children}
    </>
  );
}
