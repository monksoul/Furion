'use client';

import { DEFAULT_WIDTH_BREAKPOINTS } from '@astryxdesign/core/theme';
import { useMediaQuery } from '@astryxdesign/core/hooks';

/** 判断视口宽度是否达到 lg 断点 */
export function useWideLayout(serverDefault = true): boolean {
  return useMediaQuery(`(min-width: ${DEFAULT_WIDTH_BREAKPOINTS.lg}px)`, serverDefault);
}
