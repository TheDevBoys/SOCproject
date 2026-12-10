import DashboardContent from './DashboardContent'

export const metadata = {
  title: 'Dashboard | DevBoys',
}

// The page itself stays a server component (for the title); the live data is in DashboardContent.
export default function HomePage() {
  return <DashboardContent />
}
