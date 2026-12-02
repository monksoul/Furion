'use client';

import { DEFAULT_WIDTH_BREAKPOINTS } from '@astryxdesign/core/theme';
import { useMediaQuery } from '@astryxdesign/core/hooks';

/**
 * 是否为桌面宽度
 *
 * 服务端拿不到视口，按 `serverDefault` 返回
 *
 * @param serverDefault 服务端与测试环境的默认值，默认 true
 * @returns 视口宽度达到 md 断点时为 true
 */
export function useDesktop(serverDefault = true): boolean {
  return useMediaQuery(`(min-width: ${DEFAULT_WIDTH_BREAKPOINTS.md}px)`, serverDefault);
}

/**
 * 是否够宽到并排显示列表与详情
 *
 * @param serverDefault 服务端与测试环境的默认值，默认 true
 * @returns 视口宽度达到 xl 断点时为 true
 */
export function useMasterDetail(serverDefault = true): boolean {
  return useMediaQuery(`(min-width: ${DEFAULT_WIDTH_BREAKPOINTS.xl}px)`, serverDefault);
}

/**
 * 是否够宽到使用桌面表格
 *
 * @param serverDefault 服务端与测试环境的默认值，默认 true
 * @returns 视口宽度达到 lg 断点时为 true
 */
export function useWideDesktop(serverDefault = true): boolean {
  return useMediaQuery(`(min-width: ${DEFAULT_WIDTH_BREAKPOINTS.lg}px)`, serverDefault);
}
