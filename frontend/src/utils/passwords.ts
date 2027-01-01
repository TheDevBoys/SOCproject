export const minPasswordLength = 12
export const maxPasswordLength = 256

export function newPasswordError(password: string, confirmation: string): string | null {
  if (password.length < minPasswordLength) {
    return `Your password must be at least ${minPasswordLength} characters long.`
  }

  if (password.length > maxPasswordLength || password.trim() === '') {
    return `Password must be between ${minPasswordLength} and ${maxPasswordLength} characters and cannot contain only whitespace.`
  }

  return password === confirmation ? null : 'The passwords do not match.'
}
