'use client';

import type { ReactNode } from 'react';
import { useCallback, useState } from 'react';
import { Layout, LayoutContent, LayoutHeader, LayoutPanel } from '@astryxdesign/core/Layout';
import { HStack } from '@astryxdesign/core/HStack';
import { VStack } from '@astryxdesign/core/VStack';
import { Heading } from '@astryxdesign/core/Heading';
import { Text } from '@astryxdesign/core/Text';
import { PageRefreshContext } from '@/components/common/PageRefreshContext';
import { RefreshIndicator } from '@/components/common/RefreshIndicator';

/** 工作区页面骨架属性 */
export interface PageLayoutProps {
  /** 页面主标题 */
  title: string;
  /** 标题下的补充文字 */
  description?: string;
  /** 页头右侧的主操作区 */
  actions?: ReactNode;
  /** 页头下方附加区 */
  headerExtra?: ReactNode;
  /** 页面正文 */
  children: ReactNode;
  /** 内容最大宽度 */
  contentWidth?: number | string;
  /** 页面高度策略 */
  height?: 'fill' | 'auto';
  /** 左侧辅助栏 */
  start?: ReactNode;
  /** 正文是否可滚动 */
  isContentScrollable?: boolean;
  /** 正文内边距档位 */
  contentPadding?: 0 | 0.5 | 1 | 1.5 | 2 | 3 | 4 | 5 | 6 | 8 | 10;
  /** 内容区可访问名 */
  contentLabel?: string;
}

/** 控制台页面骨架，统一页头、正文和起始栏框架 */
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
  contentLabel,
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
  const frameWidth = contentWidth ?? 1600;
  const panelWidth = 380;
  const bodyMaxWidth = typeof frameWidth === 'number' ? Math.max(0, frameWidth - panelWidth) : frameWidth;
  const content =
    start === undefined ? (
      <HStack width="100%" justify="center">
        <VStack width="100%" maxWidth={frameWidth}>
          {children}
        </VStack>
      </HStack>
    ) : (
      <VStack width="100%" maxWidth={bodyMaxWidth}>
        {children}
      </VStack>
    );

  return (
    <PageRefreshContext.Provider value={setSectionRefreshing}>
      <Layout
        height={height}
        contentWidth={frameWidth}
        start={
          start === undefined ? undefined : (
            <LayoutPanel width={panelWidth} hasDivider padding={4} isScrollable role="complementary" label={title}>
              {start}
            </LayoutPanel>
          )
        }
        header={
          <LayoutHeader label={title} padding={4}>
            <VStack gap={3} width="100%">
              <HStack gap={4} justify="between" vAlign="center" wrap="wrap">
                <VStack gap={1}>
                  <Heading level={1}>{title}</Heading>
                  {description !== undefined ? (
                    <Text type="supporting" color="secondary">
                      {description}
                    </Text>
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
            padding={start === undefined ? (contentPadding ?? 0) : 0}
          >
            {content}
          </LayoutContent>
        }
      />
    </PageRefreshContext.Provider>
  );
}
