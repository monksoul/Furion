'use client';

import { DEFAULT_WIDTH_BREAKPOINTS } from '@astryxdesign/core/theme';
import { useMediaQuery } from '@astryxdesign/core/hooks';

/**
 * 是否为桌面宽度
 *
 * 静态导出下服务端拿不到视口，默认按桌面渲染。
 * 宽屏首帧保持桌面布局；手机端首屏由骨架遮住，脚本执行后再切到移动形态。
 *
 * @param serverDefault 服务端与测试环境的默认值，默认 true
 * @returns 视口宽度达到 md 断点时为 true
 */
export function useDesktop(serverDefault = true): boolean {
  return useMediaQuery(`(min-width: ${DEFAULT_WIDTH_BREAKPOINTS.md}px)`, serverDefault);
}
