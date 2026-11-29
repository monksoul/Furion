import * as stylex from '@stylexjs/stylex';

/** 导航栏两档宽度：折叠 72px、展开 200px。 */
export const railWidth = stylex.create({
  expanded: { width: 200 },
  collapsed: { width: 72 }
});
