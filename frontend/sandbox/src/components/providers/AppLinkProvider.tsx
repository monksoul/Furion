'use client';

import type { AnchorHTMLAttributes, ReactNode } from 'react';
import NextLink from 'next/link';
import { LinkProvider } from '@astryxdesign/core/Link';

/** Astryx 传给路由链接组件的属性。 */
interface RouterLinkProps extends Omit<AnchorHTMLAttributes<HTMLAnchorElement>, 'href'> {
  /** 站内目标地址。 */
  href: string;
  /** Astryx 兼容字段；Next Link 以 href 导航。 */
  to?: string;
  /** 链接内容。 */
  children?: ReactNode;
}

/** Next.js 路由链接：让 Astryx 生成的链接走客户端导航。 */
function RouterLink({ href, to, children, ...rest }: RouterLinkProps) {
  void to;
  return <NextLink href={href} prefetch={false} {...rest}>{children}</NextLink>;
}

/** 应用级链接提供者：Astryx 链接统一交给 Next.js 路由。 */
export function AppLinkProvider({ children }: { children: ReactNode }) {
  return <LinkProvider component={RouterLink}>{children}</LinkProvider>;
}
