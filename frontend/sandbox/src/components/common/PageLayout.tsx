'use client';

import type { ReactNode } from 'react';
import { useCallback, useState } from 'react';
import { Layout, LayoutContent, LayoutHeader } from '@astryxdesign/core/Layout';
import { HStack } from '@astryxdesign/core/HStack';
import { VStack } from '@astryxdesign/core/VStack';
import { Heading } from '@astryxdesign/core/Heading';
import { Text } from '@astryxdesign/core/Text';
import { PageRefreshContext } from '@/components/common/PageRefreshContext';
import { RefreshIndicator } from '@/components/common/RefreshIndicator';

/** 工作区页面骨架属性。 */
export interface PageLayoutProps {
  /** 页面主标题，同时是内容区的可访问名。 */
  title: string;
  /** 标题下的一句话说明。 */
  description?: string;
  /** 页头右侧的主操作区。 */
  actions?: ReactNode;
  /** 页头下方附加区，用于视图切换等整条控件。 */
  headerExtra?: ReactNode;
  /** 页面正文。 */
  children: ReactNode;
  /** 内容最大宽度，默认 1280。 */
  contentWidth?: number | string;
  /** 页面高度策略：填满视口或随内容增高，默认填满。 */
  height?: 'fill' | 'auto';
  /** 左侧辅助栏，用于列表—详情双栏布局。 */
  start?: ReactNode;
  /** 正文是否由内容区负责滚动；省略时由内容区按剩余高度决定。 */
  isContentScrollable?: boolean;
  /** 正文内边距档位，默认 4；传 0 时正文贴边。 */
  contentPadding?: 0 | 0.5 | 1 | 1.5 | 2 | 3 | 4 | 5 | 6 | 8 | 10;
  /** 内容区可访问名，默认取标题。 */
  contentLabel?: string;
}

/**
 * 控制台工作区页面骨架
 *
 * 页面标题固定在页头，正文由内容区单独滚动。页边距与页头、正文、左侧栏的对齐
 * 全部来自 Layout 的 padding 槽位，页面内不要再包一层带内边距的容器。
 */
export function PageLayout({
  title,
  description,
  actions,
  headerExtra,
  children,
  contentWidth,
  height = 'fill',
  start,
  isContentScrollable,
  contentPadding,
  contentLabel
}: PageLayoutProps) {
  const [refreshingIds, setRefreshingIds] = useState<ReadonlySet<string>>(() => new Set());
  const setSectionRefreshing = useCallback((id: string, refreshing: boolean) => {
    setRefreshingIds((current) => {
      if (current.has(id) === refreshing) {
        return current;
      }

      const next = new Set(current);
      if (refreshing) {
        next.add(id);
      } else {
        next.delete(id);
      }
      return next;
    });
  }, []);
  const isRefreshing = refreshingIds.size > 0;

  return (
    <PageRefreshContext.Provider value={setSectionRefreshing}>
      <Layout
        height={height}
        contentWidth={contentWidth ?? 1280}
        start={start}
        header={
          <LayoutHeader label={title} padding={4}>
            <VStack gap={3} width="100%">
              <HStack gap={4} justify="between" vAlign="center" wrap="wrap">
                <VStack gap={1}>
                  <Heading level={1}>{title}</Heading>
                  {description !== undefined ? (
                    <Text type="supporting" color="secondary">{description}</Text>
                  ) : null}
                </VStack>
                {actions !== undefined || isRefreshing ? (
                  <HStack gap={2} vAlign="center" wrap="wrap">
                    {isRefreshing ? <RefreshIndicator /> : null}
                    {actions}
                  </HStack>
                ) : null}
              </HStack>
              {headerExtra}
            </VStack>
          </LayoutHeader>
        }
        content={
          <LayoutContent
            label={contentLabel ?? title}
            isScrollable={isContentScrollable}
            padding={contentPadding ?? 4}
          >
            <VStack width="100%">{children}</VStack>
          </LayoutContent>
        }
      />
    </PageRefreshContext.Provider>
  );
}
