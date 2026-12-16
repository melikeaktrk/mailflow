import axios from 'axios'

export const api = axios.create({
  baseURL: import.meta.env.VITE_API_URL ?? 'http://localhost:5000',
  withCredentials: true,
  headers: { 'Content-Type': 'application/json' },
})

export function setToken(token: string | null) {
  if (token) {
    localStorage.setItem('mailflow.token', token)
    api.defaults.headers.common.Authorization = `Bearer ${token}`
  } else {
    localStorage.removeItem('mailflow.token')
    delete api.defaults.headers.common.Authorization
  }
}

const savedToken = localStorage.getItem('mailflow.token')
if (savedToken) setToken(savedToken)

api.interceptors.response.use(response => response, error => {
  if (error.response?.status === 401 && !String(error.config?.url).includes('/api/auth/')) setToken(null)
  return Promise.reject(error)
})
