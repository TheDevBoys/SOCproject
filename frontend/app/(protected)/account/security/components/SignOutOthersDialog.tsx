import Button from '../../../../../src/components/ui/Button'
import Dialog, { DialogActions } from '../../../../../src/components/ui/Dialog'

export default function SignOutOthersDialog({ count, busy, onConfirm, onClose }: {
  count: number
  busy: boolean
  onConfirm: () => void
  onClose: () => void
}) {
  return (
    <Dialog
      title="Sign out all other sessions?"
      description={`${count === 1 ? '1 other session' : `${count} other sessions`} will be signed out and must sign in again. This session stays signed in.`}
      busy={busy}
      onClose={onClose}
    >
      <DialogActions>
        <Button variant="secondary" disabled={busy} onClick={onClose}>Cancel</Button>
        <Button variant="danger" loading={busy} onClick={onConfirm}>
          {busy ? 'Signing out…' : 'Sign out other sessions'}
        </Button>
      </DialogActions>
    </Dialog>
  )
}
