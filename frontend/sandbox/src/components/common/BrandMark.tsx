'use client';

import { HStack } from '@astryxdesign/core/HStack';

/** 品牌标识地址：相对当前语言段的控制台页面，所有页面深度一致。 */
export const BRAND_LOGO_SRC = '../../logo.svg';

/** 品牌标识属性。 */
export interface BrandMarkProps {
  /** 图标边长像素，默认 24；控制台只用 24、40、48 三档。 */
  size?: 24 | 40 | 48;
}

/**
 * 品牌标识
 *
 * 全站只用这一个品牌图标来源；旁边始终有产品名文字，图片对读屏器隐藏。
 */
export function BrandMark({ size = 24 }: BrandMarkProps) {
  return (
    <HStack width={size} height={size} vAlign="center" justify="center">
      <img
        src={BRAND_LOGO_SRC}
        alt=""
        width={size}
        height={size}
        draggable={false}
        decoding="async"
      />
    </HStack>
  );
}
