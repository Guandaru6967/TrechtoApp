/** @type {import('tailwindcss').Config} */
module.exports = {
 content: [
  "./**/*.{razor,html,cshtml}",
  "../TrechtoStreamSDK.Client/**/*.{razor,html,cshtml,js}",
 ],
  theme: {
   extend:
   {
    colors:
    {
     ThemeColorA: "#0642A0",
     ThemeColorB: "#292828",
     ThemeColorC: "#707070",
     ThemeColorD: "#FFFFFF",
     ThemeColorE: "#BDD9FF",
      
 background: {
  50: '#FFFFFF',  /* White */
   100: '#F8FAFC',
    200: '#E2E8F0',
     900: '#000000', /* Black */
                        },
 primary: {
  50: '#EFF6FF',  /* Blue 3: Light Ice */
   100: '#DBEAFE',
    500: '#3B82F6',
     600: '#2563EB', /* Blue 1: Vibrant Primary */
      700: '#1D4ED8',
       900: '#1E3A8A', /* Blue 2: Deep Navy */
                        },
 neutral: {
  50: '#FAFAFA',
   100: '#F5F5F5',
    200: '#E5E5E5',
     300: '#D4D4D4',
      400: '#A3A3A3',
       500: '#737373',
        600: '#525252',
         700: '#404040',
          800: '#262626',
           900: '#000000', /* Pure Black Text */
                        
},
/*     background: {
      50: 'rgb(var(--color-background-50) / <alpha-value>)',
      100: 'rgb(var(--color-background-100) / <alpha-value>)',
      200: 'rgb(var(--color-background-200) / <alpha-value>)',
      900: 'rgb(var(--color-background-900) / <alpha-value>)',
     }*/
     
   /*  primary: {
      50: 'rgb(var(--color-primary-50) / <alpha-value>)',
      100: 'rgb(var(--color-primary-100) / <alpha-value>)',
      500: 'rgb(var(--color-primary-500) / <alpha-value>)',
      600: 'rgb(var(--color-primary-600) / <alpha-value>)',
      700: 'rgb(var(--color-primary-700) / <alpha-value>)',
     },*/
/*     neutral: {
      50: 'rgb(var(--color-neutral-50) / <alpha-value>)',
      100: 'rgb(var(--color-neutral-100) / <alpha-value>)',
      200: 'rgb(var(--color-neutral-200) / <alpha-value>)',
      300: 'rgb(var(--color-neutral-300) / <alpha-value>)',
      400: 'rgb(var(--color-neutral-400) / <alpha-value>)',
      500: 'rgb(var(--color-neutral-500) / <alpha-value>)',
      600: 'rgb(var(--color-neutral-600) / <alpha-value>)',
      700: 'rgb(var(--color-neutral-700) / <alpha-value>)',
      800: 'rgb(var(--color-neutral-800) / <alpha-value>)',
      900: 'rgb(var(--color-neutral-900) / <alpha-value>)',
     },*/
     danger: {
      500: '#EF4444',
      600: '#DC2626',
     }
    },
    fontFamily: {
     heading: ['var(--font-heading-name)', 'sans-serif'],
     body: ['var(--font-body-name)', 'sans-serif'],
    },
    spacing: {
     base: 'var(--space-base)',
    },
    borderRadius: {
     small: 'var(--radius-small)',
     large: 'var(--radius-large)',
     pill: '9999px',
    },

    boxShadow: {
     custom: 'var(--shadow-custom)',
     'custom-hover': 'var(--shadow-custom-hover)',
     'glass': '0 8px 32px 0 rgba(31, 38, 135, 0.15)',
    },
   },
  },
  plugins: [],
}

