'use client';

import { HStack } from '@astryxdesign/core/HStack';

/** 品牌图标路径，相对当前语言段的控制台页面 */
export const BRAND_LOGO_SRC = '../../logo.svg';

/** 品牌标识属性 */
export interface BrandMarkProps {
  /** 图标边长像素，默认 24；控制台只用 24、40、48 三档 */
  size?: 24 | 40 | 48;
}

/** 品牌图标，读屏器会跳过图片 */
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
