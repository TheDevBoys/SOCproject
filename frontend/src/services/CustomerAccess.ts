import type { CustomerAccess, AccessRequest } from '../types/customerAccess'

export async function getCustomerAccess(): Promise<CustomerAccess[]> {
    const response = await fetch('/api/customer-access', {
        method: 'GET',
        headers: {
            'Content-Type': 'application/json'
        }
    });

    if (!response.ok) {
        throw new Error('Failed to fetch customer access information');
    }

    return response.json();
}

export async function grantAccess(request: AccessRequest): Promise<void> {
    const response = await fetch('/api/customer-access/grant', {
        method: 'POST',
        headers: {
            'Content-Type': 'application/json'
        },
        body: JSON.stringify(request)
    });

    if (!response.ok) {
        throw new Error('Failed to grant customer access');
    }
}

export async function revokeAccess(userId: number, customer: string): Promise<void> {
    const response = await fetch(`/api/customer-access/revoke`, {
        method: 'POST',
        headers: {
            'Content-Type': 'application/json'
        },
        body: JSON.stringify({ userId, customer })
    });

    if (!response.ok) {
        throw new Error('Failed to revoke customer access');
    }
}