/** @type {import('next').NextConfig} */
const nextConfig = {
  output: 'standalone',
  poweredByHeader: false,
  // 固定子路径挂载，构建一次即可在任意宿主上复用
  basePath: process.env.NEXT_BASE_PATH || '/furion/-/sample-node-ssr'
};

export default nextConfig;
