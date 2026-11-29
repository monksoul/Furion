/** @type {import('next').NextConfig} */
const nextConfig = {
  output: 'standalone',
  poweredByHeader: false,
  basePath: process.env.NEXT_BASE_PATH || undefined
};

export default nextConfig;
