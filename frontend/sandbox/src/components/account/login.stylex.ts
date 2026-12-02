import * as stylex from '@stylexjs/stylex';
import { colorVars, spacingVars } from '@astryxdesign/core/theme/tokens.stylex';

/** 网格单元尺寸，取两个间距刻度 */
const gridStep = `calc(${spacingVars['--spacing-5']} * 2)`;

/** 登录页画布样式，含网格线与顶部高光 */
export const loginStyles = stylex.create({
  blueprint: {
    width: '100%',
    backgroundColor: colorVars['--color-background-body'],
    backgroundImage: [
      `linear-gradient(color-mix(in srgb, ${colorVars['--color-border']} 28%, transparent) 1px, transparent 1px)`,
      `linear-gradient(90deg, color-mix(in srgb, ${colorVars['--color-border']} 28%, transparent) 1px, transparent 1px)`,
      `radial-gradient(52% 44% at 50% -6%, ${colorVars['--color-overlay-hover']}, transparent 70%)`
    ].join(', '),
    backgroundSize: `${gridStep} ${gridStep}, ${gridStep} ${gridStep}, 100% 100%`
  }
});
