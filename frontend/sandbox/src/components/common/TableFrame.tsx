'use client';

import type { CSSProperties, ReactNode } from 'react';
import { VStack } from '@astryxdesign/core/VStack';

/** 把容器内边距变量清零，表格横线留在内容区内 */
const NO_CONTAINER_BLEED = {
  '--container-padding-inline-start': '0px',
  '--container-padding-inline-end': '0px'
} as CSSProperties;

/** 表格页框属性 */
export interface TableFrameProps {
  /** 表格内容 */
  children: ReactNode;
}

/** 表格页框，去掉表格容器的左右内边距 */
export function TableFrame({ children }: TableFrameProps) {
  return <VStack width="100%" style={NO_CONTAINER_BLEED}>{children}</VStack>;
}
