'use client';

import { DEFAULT_WIDTH_BREAKPOINTS } from '@astryxdesign/core/theme';
import { useMediaQuery } from '@astryxdesign/core/hooks';

/** 是否为桌面宽度 */
export function useDesktop(serverDefault = true): boolean {
  return useMediaQuery(`(min-width: ${DEFAULT_WIDTH_BREAKPOINTS.md}px)`, serverDefault);
}

/** 是否够宽到并排显示列表与详情 */
export function useMasterDetail(serverDefault = true): boolean {
  return useMediaQuery(`(min-width: ${DEFAULT_WIDTH_BREAKPOINTS.xl}px)`, serverDefault);
}

/** 是否够宽到使用桌面表格 */
export function useWideDesktop(serverDefault = true): boolean {
  return useMediaQuery(`(min-width: ${DEFAULT_WIDTH_BREAKPOINTS.lg}px)`, serverDefault);
}
