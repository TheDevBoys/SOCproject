/** @type {import('next').NextConfig} */
module.exports = {
  experimental: {
    agentUpgrade: 'security',
  },

  turbopack: {
    root: __dirname,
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
