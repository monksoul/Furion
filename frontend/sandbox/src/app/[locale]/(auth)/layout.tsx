/**
 * 认证相关页面的路由布局
 *
 * 登录、无权限与未找到页面共用语言段根布局的主题与文案，
 * 布局本身只做透传，不引入控制台外壳的导航、顶栏与任务托盘。
 */
export default function AuthLayout({ children }: { children: React.ReactNode }) {
  return children;
}
