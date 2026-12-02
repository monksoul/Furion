'use client';

import type { AnchorHTMLAttributes, ReactNode } from 'react';
import NextLink from 'next/link';
import { LinkProvider } from '@astryxdesign/core/Link';

/** Astryx 传给路由链接组件的属性 */
interface RouterLinkProps extends Omit<AnchorHTMLAttributes<HTMLAnchorElement>, 'href'> {
  /** 站内目标地址 */
  href: string;
  /** Astryx 传入的字段，代码里不使用 */
  to?: string;
  /** 链接内容 */
  children?: ReactNode;
}

/** 用 Next.js Link 渲染链接 */
function RouterLink({ href, to, children, ...rest }: RouterLinkProps) {
  void to;
  return <NextLink href={href} prefetch={false} {...rest}>{children}</NextLink>;
}

/** 应用级链接提供者，Astryx 链接交给 Next.js 路由 */
export function AppLinkProvider({ children }: { children: ReactNode }) {
  return <LinkProvider component={RouterLink}>{children}</LinkProvider>;
}
