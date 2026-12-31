import ReportSkeleton from './components/ReportSkeleton'
import Page, { PageHeader } from '../../../src/components/ui/Page'

export default function Loading() {
  return (
    <Page>
      <PageHeader title="SOC reports" description="How the SOC performs over a longer period. The dashboard shows what is happening now; this page shows the trend." />
      <ReportSkeleton />
    </Page>
  )
}
