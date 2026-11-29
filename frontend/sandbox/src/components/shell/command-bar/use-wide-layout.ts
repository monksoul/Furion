'use client';

import { DEFAULT_WIDTH_BREAKPOINTS } from '@astryxdesign/core/theme';
import { useMediaQuery } from '@astryxdesign/core/hooks';

/**
 * 是否够宽到同时展示全部命令栏图标。
 *
 * lg 以下把主题与语言收进账户菜单；服务端渲染按宽松值处理。
 *
 * @param serverDefault 服务端与测试环境的默认值，默认 true
 * @returns 视口宽度达到 lg 断点时为 true
 */
export function useWideLayout(serverDefault = true): boolean {
  return useMediaQuery(`(min-width: ${DEFAULT_WIDTH_BREAKPOINTS.lg}px)`, serverDefault);
}
