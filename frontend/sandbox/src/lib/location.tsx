'use client';

import { createContext, useContext, useEffect, useState, type ReactNode } from 'react';
import { usePathname } from 'next/navigation';
import { resolveAdminBase } from '@/lib/api/base';

const LocationContext = createContext('');

/** 监听原生 query 写入与浏览器历史，向 React 树提供统一地址。 */
export function LocationProvider({ children }: { children: ReactNode }) {
  const pathname = usePathname();
  const [location, setLocation] = useState('');

  useEffect(() => {
    const sync = (): void => {
      setLocation(window.location.pathname + window.location.search);
    };
    sync();
    window.addEventListener('popstate', sync);
    window.addEventListener('furion:location', sync);
    return () => {
      window.removeEventListener('popstate', sync);
      window.removeEventListener('furion:location', sync);
    };
  }, [pathname]);

  return <LocationContext.Provider value={location}>{children}</LocationContext.Provider>;
}

/** 当前路径与查询串；服务端渲染时为空字符串。 */
export function useLocation(): string {
  return useContext(LocationContext);
}

/** 从实时地址推导挂载基地址，取不到时回退文档根。 */
export function useAdminBase(locale: string): string {
  const location = useLocation();
  if (location.length === 0) return '/';
  const pathname = location.split('?')[0] ?? '/';
  return resolveAdminBase(pathname, locale);
}
