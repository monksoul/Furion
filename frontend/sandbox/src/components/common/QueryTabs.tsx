'use client';

import type { ReactNode } from 'react';
import { SegmentedControl, SegmentedControlItem } from '@astryxdesign/core/SegmentedControl';
import { writeQuery } from '@/lib/query';

/** 单个工作区页签。 */
export interface QueryTab {
  /** 页签名，同时写入 query。 */
  value: string;
  /** 页签显示文案。 */
  label: string;
  /** 页签图标。 */
  icon?: ReactNode;
}

/** 分段工作区切换属性。 */
export interface QueryTabsProps {
  /** 控件可访问名。 */
  label: string;
  /** 当前页签名。 */
  value: string;
  /** 全部页签。 */
  tabs: QueryTab[];
  /** 写入 query 的键名，默认 view。 */
  viewKey?: string;
}

/** 分段工作区切换，用 push 历史把视图写入 query。 */
export function QueryTabs({ label, value, tabs, viewKey = 'view' }: QueryTabsProps) {
  return (
    <SegmentedControl
      label={label}
      value={value}
      onChange={(next) => {
        writeQuery((params) => {
          params.set(viewKey, next);
          params.delete('id');
          params.delete('action');
          params.delete('page');
        }, 'push');
      }}
    >
      {tabs.map((tab) => (
        <SegmentedControlItem key={tab.value} value={tab.value} label={tab.label} icon={tab.icon} />
      ))}
    </SegmentedControl>
  );
}
