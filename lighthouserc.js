/** @type {import('@lhci/cli').LighthouseRCConfig} */
const base = (process.env.LHCI_BASE_URL || 'http://localhost:5000').replace(/\/$/, '');

module.exports = {
  ci: {
    collect: {
      url: [
        `${base}/`,
        `${base}/p/demo`,
        `${base}/s/demo/classes`,
      ],
      settings: {
        emulatedFormFactor: 'mobile',
        throttlingMethod: 'simulate',
        screenEmulation: {
          mobile: true,
          width: 390,
          height: 844,
          deviceScaleFactor: 3,
          disabled: false,
        },
      },
      numberOfRuns: 3,
    },
    assert: {
      assertions: {
        // Core Web Vitals — mobile profile (acceptance criteria thresholds)
        'largest-contentful-paint': ['error', { maxNumericValue: 2500 }],
        'cumulative-layout-shift': ['error', { maxNumericValue: 0.1 }],
        'interaction-to-next-paint': ['error', { maxNumericValue: 200 }],
        // Informational
        'first-contentful-paint': ['warn', { maxNumericValue: 1800 }],
        'categories:accessibility': ['warn', { minScore: 0.9 }],
      },
    },
    upload: {
      target: 'temporary-public-storage',
    },
  },
};
