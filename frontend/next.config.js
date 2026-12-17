/** @type {import('next').NextConfig} */
module.exports = {
  turbopack: {
    root: __dirname,
  },

  // Beveiligingsheaders op elke pagina (OWASP A02). Een volledige Content-Security-Policy staat
  // nog niet aan: Next.js zet inline scripts in de pagina, daarvoor zijn eerst nonces nodig.
  async headers() {
    return [
      {
        source: '/:path*',
        headers: [
          { key: 'X-Frame-Options', value: 'DENY' },
          { key: 'Content-Security-Policy', value: "frame-ancestors 'none'" },
          { key: 'X-Content-Type-Options', value: 'nosniff' },
          { key: 'Referrer-Policy', value: 'strict-origin-when-cross-origin' },
          { key: 'Permissions-Policy', value: 'camera=(), microphone=(), geolocation=()' },
          { key: 'Strict-Transport-Security', value: 'max-age=31536000' },
        ],
      },
    ]
  },

  async rewrites() {
    return [
      {
        source: '/api/:path*',
        destination: `${process.env.API_URL}/api/:path*`,
      },
    ]
  },
}
