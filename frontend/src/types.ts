export type Contact = {
  id: number
  firstName: string
  lastName: string
  email: string
  isActive: boolean
  isSubscribed: boolean
  createdAt: string
}

export type Campaign = {
  id: number
  name: string
  subject: string
  status: string
  scheduledAt: string | null
  createdAt: string
  recipientCount: number
  sentCount: number
  failedCount: number
}

export type Group = {
  id: number
  name: string
  description: string | null
  memberCount: number
  createdAt: string
}

export type DashboardData = {
  totalContacts: number
  activeSubscribers: number
  totalCampaigns: number
  scheduledCampaigns: number
  draftCampaigns: number
  sent: number
  failed: number
  recentCampaigns: Array<{ id: number; name: string; status: string; createdAt: string; recipientCount: number }>
}

export type EmailAccount = {
  id: number
  senderName: string
  senderEmail: string
  smtpHost: string
  smtpPort: number
  smtpUsername: string
  enableSsl: boolean
  isActive: boolean
  hasPassword: boolean
}
