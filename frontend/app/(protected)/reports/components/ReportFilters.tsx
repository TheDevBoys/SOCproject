import DropDown from '../../../../src/components/ui/DropDown'
import Button from '../../../../src/components/ui/Button'
import type { ReportCustomer } from '../../../../src/types/reports'
import styles from '../page.module.css'

type ReportFiltersProps = {
  customers: ReportCustomer[]
  customerId: number | null
  onCustomerChange: (customerId: number | null) => void
  onExport: () => void
  exportDisabled: boolean
}

export default function ReportFilters({ customers, customerId, onCustomerChange, onExport, exportDisabled }: ReportFiltersProps) {
  return (
    <div className={[styles.reportsFilter, styles.noPrint].join(' ')}>
      <DropDown
        aria-label="Customer filter"
        value={customerId === null ? 'all' : String(customerId)}
        onChange={event => onCustomerChange(event.target.value === 'all' ? null : Number(event.target.value))}
      >
        <option value="all">All authorized customers ({customers.length})</option>
        {customers.map(customer => (
          <option key={customer.id} value={customer.id}>{customer.name}</option>
        ))}
      </DropDown>
      <Button
        variant="secondary"
        type="button"
        onClick={onExport}
        disabled={exportDisabled}
        title="Opens the print dialog. Choose Save as PDF to export the report."
      >
        Export (PDF)
      </Button>
    </div>
  )
}
