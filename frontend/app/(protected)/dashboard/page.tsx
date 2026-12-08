import DailyAlertsChart from '../../../src/components/dashboard/DailyAlertsCharts';
import CaseTable from '../../../src/components/dashboard/CaseTable';
import styles from './page.module.css'

export const metadata = {
  title: 'Dashboard | DevBoys',
}

export default function HomePage() {
  return (
    <main className={`${styles.main} ${styles.dashboardContent}`}>
      <h1 className={styles.title}>Dashboard</h1>
      <p className={styles.description}>What needs attention now, sorted by SLA pressure.</p>

      <div className={styles.dashboardCards}>
        <section className={styles.metricCard}>
          <h2>Open Alerts</h2>
          <strong>12,480</strong>
          <p>4,212 received in the last hour</p>
        </section>

        <section className={styles.metricCard}>
          <h2>Open Cases</h2>
          <strong>47</strong>
          <p>9 waiting for the customer</p>
        </section>

        <section className={styles.metricCard}>
          <h2>SLA's at risk</h2>
          <strong className={styles.riskValue}>2</strong>
          <p>within 1 hour</p>
        </section>

        <section className={styles.metricCard}>
          <h2>Average run time</h2>
          <strong>06:12</strong>
          <p>min:sec; last 24 hours</p>
        </section>
      </div>

      <div className={styles.reportOverview}>
        <CaseTable />
        <DailyAlertsChart />
      </div>

      <div className={styles.dashboardCharts}>
        <section className={styles.card} aria-labelledby="open-work-tier">
          <header className={styles.cardHeader}>
            <h3 id="open-work-tier">Open work per tier</h3>
          </header>
          <div className={styles.tierChart}>
            <div className={styles.tierRow}>
              <div className={styles.tierLabel}><span>Tier 1</span><strong>31 open</strong></div>
              <div className={styles.progressTrack}><div className={styles.progressFill} style={{ width: '100%' }} /></div>
            </div>
            <div className={styles.tierRow}>
              <div className={styles.tierLabel}><span>Tier 2</span><strong>12 open</strong></div>
              <div className={styles.progressTrack}><div className={styles.progressFill} style={{ width: '39%' }} /></div>
            </div>
            <div className={styles.tierRow}>
              <div className={styles.tierLabel}><span>Tier 3</span><strong>4 open</strong></div>
              <div className={styles.progressTrack}><div className={styles.progressFill} style={{ width: '13%' }} /></div>
            </div>
            <p className={styles.chartNote}>New tickets always start at Tier 1 and move up a level when escalated.</p>
          </div>
        </section>

        <section className={styles.card} aria-labelledby="open-alerts-source">
          <header className={styles.cardHeader}>
            <h3 id="open-alerts-source">Open alerts by source</h3>
          </header>
          <div className={styles.sourceChart}>
            <div className={styles.stackedBar} aria-label="Open alerts: SIEM 61 percent, EDR 27 percent, NDR 12 percent">
              <span className={styles.siemBar} style={{ width: '61%' }} />
              <span className={styles.edrBar} style={{ width: '27%' }} />
              <span className={styles.ndrBar} style={{ width: '12%' }} />
            </div>
            <div className={styles.sourceLegend}>
              <div className={styles.sourceRow}>
                <span className={styles.sourceName}><i className={styles.siemDot} />SIEM</span>
                <strong>61%</strong>
                <span className={styles.sourceCount}>7,613 alerts</span>
              </div>
              <div className={styles.sourceRow}>
                <span className={styles.sourceName}><i className={styles.edrDot} />EDR</span>
                <strong>27%</strong>
                <span className={styles.sourceCount}>3,370 alerts</span>
              </div>
              <div className={styles.sourceRow}>
                <span className={styles.sourceName}><i className={styles.ndrDot} />NDR</span>
                <strong>12%</strong>
                <span className={styles.sourceCount}>1,497 alerts</span>
              </div>
            </div>
          </div>
        </section>
      </div>
    </main>
  );
}