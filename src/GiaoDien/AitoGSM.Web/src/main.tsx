import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import App from './App'
import './styles.css'
import { napUmami } from './doluong'

napUmami() // WEB-08: đo lường (chỉ khi cấu hình VITE_UMAMI_*)

createRoot(document.getElementById('root')!).render(<StrictMode><App /></StrictMode>)
