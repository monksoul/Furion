import * as stylex from '@stylexjs/stylex';
import { colorVars, radiusVars } from '@astryxdesign/core/theme/tokens.stylex';

/** 插件图标底板：中性背景、容器圆角、裁剪溢出。 */
export const pluginIconTile = stylex.create({
  tile: {
    backgroundColor: colorVars['--color-background-muted'],
    borderRadius: radiusVars['--radius-container'],
    overflow: 'hidden',
    flexShrink: 0
  }
}).tile;
