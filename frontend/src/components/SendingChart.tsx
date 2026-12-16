import { Bar, BarChart, CartesianGrid, Cell, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts'

export default function SendingChart({ sent, failed }: { sent: number; failed: number }) {
  return <section className="panel chart-panel">
    <div className="panel-heading"><div><h2>Gönderim sonuçları</h2><p>Gerçek e-posta günlüklerinden</p></div></div>
    <div className="chart-area"><ResponsiveContainer width="100%" height={185}>
      <BarChart data={[{ status: 'Başarılı', count: sent }, { status: 'Başarısız', count: failed }]} margin={{ top: 8, right: 12, left: -20, bottom: 0 }}>
        <CartesianGrid stroke="#eef0f5" vertical={false} />
        <XAxis dataKey="status" axisLine={false} tickLine={false} tick={{ fill: '#8f99ab', fontSize: 10 }} />
        <YAxis allowDecimals={false} axisLine={false} tickLine={false} tick={{ fill: '#a0a9b8', fontSize: 9 }} />
        <Tooltip cursor={{ fill: '#f7f8fc' }} />
        <Bar dataKey="count" name="E-posta" radius={[5, 5, 0, 0]} barSize={38}>
          <Cell fill="#54b393" /><Cell fill="#e58a83" />
        </Bar>
      </BarChart>
    </ResponsiveContainer></div>
  </section>
}
