export const metadata = {
  title: 'Furion Node SSR Sample',
  description: 'Next.js standalone SSR process plugin sample'
};

export default function RootLayout({ children }) {
  return (
    <html lang="en">
      <body>{children}</body>
    </html>
  );
}
