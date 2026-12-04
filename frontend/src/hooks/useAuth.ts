'use client'

import { useContext } from 'react'
import { AuthContext, type AuthContextValue } from '../components/auth/AuthProvider'

type UseAuth = AuthContextValue & {
  isAuthenticated: boolean
}


export function useAuth(): UseAuth {
  const context = useContext(AuthContext)

  return {
    ...context,
    isAuthenticated: context.user !== null,
  }
}
