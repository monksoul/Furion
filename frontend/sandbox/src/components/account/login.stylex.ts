import * as stylex from '@stylexjs/stylex';
import { colorVars, spacingVars } from '@astryxdesign/core/theme/tokens.stylex';

/** 网格单元尺寸：取两个间距刻度，保持与排版节奏一致。 */
const gridStep = `calc(${spacingVars['--spacing-5']} * 2)`;

/**
 * 登录页画布
 *
 * 浅色是工程网格，深色随主题切换；网格线取边框 token，
 * 顶部叠一层很淡的高光，让居中卡片有承接。
 */
export const loginStyles = stylex.create({
  blueprint: {
    width: '100%',
    backgroundColor: colorVars['--color-background-body'],
    backgroundImage: [
      `linear-gradient(${colorVars['--color-border']} 1px, transparent 1px)`,
      `linear-gradient(90deg, ${colorVars['--color-border']} 1px, transparent 1px)`,
      `radial-gradient(52% 44% at 50% -6%, ${colorVars['--color-overlay-hover']}, transparent 70%)`
    ].join(', '),
    backgroundSize: `${gridStep} ${gridStep}, ${gridStep} ${gridStep}, 100% 100%`
  }
});
