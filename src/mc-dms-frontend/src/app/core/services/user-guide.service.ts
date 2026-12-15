import { Injectable, signal, computed, inject } from '@angular/core';
import { Router } from '@angular/router';
import { AuthService } from './auth.service';

export type GuideRole = 'maker' | 'checker' | 'supervisor' | 'lifecycle' | 'shortcuts' | 'faq';
export type GuideLang = 'en' | 'hi';

export interface TourStep {
  targetSelector: string;
  titleEn: string;
  titleHi: string;
  contentEn: string;
  contentHi: string;
  placement: 'top' | 'bottom' | 'left' | 'right' | 'center';
  roleBadgeEn: string;
  roleBadgeHi: string;
  route?: string;
  actionHintEn?: string;
  actionHintHi?: string;
}

@Injectable({
  providedIn: 'root',
})
export class UserGuideService {
  private readonly router = inject(Router);
  private readonly authService = inject(AuthService);

  // Language State: 'en' (English) | 'hi' (Hindi)
  readonly language = signal<GuideLang>('hi');

  // Speech (Voice Narration) State
  readonly isSpeaking = signal<boolean>(false);
  readonly speechSupported = signal<boolean>(typeof window !== 'undefined' && 'speechSynthesis' in window);
  readonly autoVoiceEnabled = signal<boolean>(false);

  // Modal State
  readonly isManualOpen = signal<boolean>(false);
  readonly activeTab = signal<GuideRole>('lifecycle');
  readonly searchQuery = signal<string>('');

  // Tour State
  readonly isTourActive = signal<boolean>(false);
  readonly currentStepIndex = signal<number>(0);
  readonly activeTourSteps = signal<TourStep[]>([]);

  // Computed Current Step
  readonly currentStep = computed<TourStep | null>(() => {
    const steps = this.activeTourSteps();
    const idx = this.currentStepIndex();
    if (!steps || steps.length === 0 || idx < 0 || idx >= steps.length) {
      return null;
    }
    return steps[idx];
  });

  readonly totalSteps = computed<number>(() => this.activeTourSteps().length);

  constructor() {
    // Restore saved language preference if any
    if (typeof localStorage !== 'undefined') {
      const savedLang = localStorage.getItem('mc_dms_guide_lang') as GuideLang;
      if (savedLang === 'en' || savedLang === 'hi') {
        this.language.set(savedLang);
      }
      const savedVoice = localStorage.getItem('mc_dms_guide_autovoice');
      if (savedVoice === 'true') {
        this.autoVoiceEnabled.set(true);
      }
    }
  }

  setLanguage(lang: GuideLang): void {
    this.language.set(lang);
    if (typeof localStorage !== 'undefined') {
      localStorage.setItem('mc_dms_guide_lang', lang);
    }
    if (this.isSpeaking()) {
      this.stopSpeech();
    }
  }

  toggleLanguage(): void {
    const nextLang = this.language() === 'en' ? 'hi' : 'en';
    this.setLanguage(nextLang);
  }

  toggleAutoVoice(): void {
    const nextVal = !this.autoVoiceEnabled();
    this.autoVoiceEnabled.set(nextVal);
    if (typeof localStorage !== 'undefined') {
      localStorage.setItem('mc_dms_guide_autovoice', String(nextVal));
    }
  }

  /**
   * Speak narration text using offline browser Web Speech API
   */
  speak(text: string, customLang?: GuideLang): void {
    if (typeof window === 'undefined' || !('speechSynthesis' in window)) return;

    this.stopSpeech();

    const cleanText = text
      .replace(/<[^>]*>/g, ' ')
      .replace(/[*#`_~[\]()]/g, ' ')
      .replace(/\s+/g, ' ')
      .trim();

    if (!cleanText) return;

    const lang = customLang || this.language();
    const utterance = new SpeechSynthesisUtterance(cleanText);

    utterance.lang = lang === 'hi' ? 'hi-IN' : 'en-IN';
    utterance.rate = lang === 'hi' ? 0.92 : 0.96; // comfortable listening pace
    utterance.pitch = 1.0;

    // Try finding an appropriate voice
    const voices = window.speechSynthesis.getVoices();
    if (voices && voices.length > 0) {
      const targetPrefix = lang === 'hi' ? 'hi' : 'en';
      const matchedVoice = voices.find(
        (v) => v.lang.toLowerCase().startsWith(targetPrefix) && (v.name.includes('India') || v.name.includes('Google') || v.name.includes('Microsoft'))
      ) || voices.find((v) => v.lang.toLowerCase().startsWith(targetPrefix));

      if (matchedVoice) {
        utterance.voice = matchedVoice;
      }
    }

    utterance.onstart = () => {
      this.isSpeaking.set(true);
    };

    utterance.onend = () => {
      this.isSpeaking.set(false);
    };

    utterance.onerror = () => {
      this.isSpeaking.set(false);
    };

    window.speechSynthesis.speak(utterance);
  }

  stopSpeech(): void {
    if (typeof window !== 'undefined' && 'speechSynthesis' in window) {
      window.speechSynthesis.cancel();
    }
    this.isSpeaking.set(false);
  }

  /** Narrate the currently active step in the tour */
  narrateCurrentStep(): void {
    const step = this.currentStep();
    if (!step) return;

    if (this.isSpeaking()) {
      this.stopSpeech();
      return;
    }

    const isHi = this.language() === 'hi';
    const title = isHi ? step.titleHi : step.titleEn;
    const content = isHi ? step.contentHi : step.contentEn;
    const hint = isHi ? step.actionHintHi : step.actionHintEn;

    const textToRead = `${title}. ${content}. ${hint ? (isHi ? 'निर्देश: ' : 'Hint: ') + hint : ''}`;
    this.speak(textToRead, this.language());
  }

  /** Open the interactive manual, optionally jumping to a specific role tab */
  openManual(preferredTab?: GuideRole): void {
    if (preferredTab) {
      this.activeTab.set(preferredTab);
    } else {
      this.activeTab.set(this.detectDefaultRoleTab());
    }
    this.isManualOpen.set(true);
  }

  closeManual(): void {
    this.stopSpeech();
    this.isManualOpen.set(false);
  }

  setTab(tab: GuideRole): void {
    this.activeTab.set(tab);
    if (this.isSpeaking()) {
      this.stopSpeech();
    }
  }

  setSearchQuery(query: string): void {
    this.searchQuery.set(query);
  }

  /** Detect user role to show most relevant manual tab */
  detectDefaultRoleTab(): GuideRole {
    const user = this.authService.currentUser();
    if (!user) return 'lifecycle';

    const roleStr = String(user.role ?? '').toLowerCase().replace(/[\s_]/g, '');
    const level = user.roleLevel;

    if (roleStr.includes('checker') || level === 5 || level === 8) {
      return 'checker';
    }
    if (roleStr.includes('maker') || roleStr.includes('operator') || roleStr.includes('staff') || level === 4 || level === 7) {
      return 'maker';
    }
    if (roleStr.includes('supervis') || roleStr.includes('admin') || level === 1 || level === 2 || level === 9) {
      return 'supervisor';
    }
    return 'lifecycle';
  }

  /** Start a guided tour based on user role or custom key */
  startTour(tourType?: 'maker' | 'checker' | 'supervisor' | 'lifecycle'): void {
    this.closeManual();
    const type = tourType || this.detectDefaultRoleTab();
    const steps = this.buildTourSteps(type as GuideRole);

    if (steps.length === 0) return;

    this.activeTourSteps.set(steps);
    this.currentStepIndex.set(0);
    this.isTourActive.set(true);

    this.executeCurrentStepRoute();

    if (this.autoVoiceEnabled()) {
      setTimeout(() => this.narrateCurrentStep(), 400);
    }
  }

  nextStep(): void {
    if (this.currentStepIndex() < this.totalSteps() - 1) {
      this.currentStepIndex.update((i) => i + 1);
      this.executeCurrentStepRoute();
      if (this.autoVoiceEnabled()) {
        setTimeout(() => this.narrateCurrentStep(), 400);
      }
    } else {
      this.exitTour();
    }
  }

  prevStep(): void {
    if (this.currentStepIndex() > 0) {
      this.currentStepIndex.update((i) => i - 1);
      this.executeCurrentStepRoute();
      if (this.autoVoiceEnabled()) {
        setTimeout(() => this.narrateCurrentStep(), 400);
      }
    }
  }

  exitTour(): void {
    this.stopSpeech();
    this.isTourActive.set(false);
    this.currentStepIndex.set(0);
    this.activeTourSteps.set([]);
    if (typeof localStorage !== 'undefined') {
      localStorage.setItem('mc_dms_manual_welcomed', 'true');
    }
  }

  private executeCurrentStepRoute(): void {
    const step = this.currentStep();
    if (step && step.route && this.router.url !== step.route) {
      this.router.navigateByUrl(step.route);
    }
  }

  private buildTourSteps(role: GuideRole): TourStep[] {
    switch (role) {
      case 'maker':
        return [
          {
            targetSelector: '[data-tour="topbar-user"]',
            titleEn: 'Welcome, Maker / Operator!',
            titleHi: 'स्वागत है, मेकर / स्कैनिंग ऑपरेटर!',
            contentEn: 'Your role handles document intake, scanning, AI OCR text extraction, and dynamic metadata entry.',
            contentHi: 'आपका काम दस्तावेज़ स्कैन करना, AI OCR से पंजाबी व अंग्रेज़ी टेक्स्ट निकालना और फ़ॉर्म में सही विवरण भरना है।',
            placement: 'bottom',
            roleBadgeEn: 'Maker Step 1 of 5',
            roleBadgeHi: 'मेकर चरण 1 / 5',
            actionHintEn: 'Check your login name, assigned department, and system status.',
            actionHintHi: 'अपना नाम, विभाग और सिस्टम की स्थिति यहाँ देख सकते हैं।',
          },
          {
            targetSelector: '[data-tour="nav-upload"]',
            titleEn: '1. Document Upload & Ingestion',
            titleHi: '1. दस्तावेज़ अपलोड करें',
            contentEn: 'Upload single or bulk scanned PDFs (200-300 DPI, multi-page). You can preview files before indexing.',
            contentHi: 'स्कैन की गई PDF फाइल (200 से 300 DPI) यहाँ अपलोड करें। आप इंडेक्सिंग से पहले फाइल का प्रीव्यू देख सकते हैं।',
            placement: 'right',
            roleBadgeEn: 'Maker Step 2 of 5',
            roleBadgeHi: 'मेकर चरण 2 / 5',
            route: '/documents/upload',
            actionHintEn: 'Supports PDF, TIFF, JPG with drag-and-drop ingestion.',
            actionHintHi: 'फाइल को सीधे ड्रैग-एंड-ड्रॉप करके भी अपलोड कर सकते हैं।',
          },
          {
            targetSelector: '[data-tour="nav-metadata-entry"]',
            titleEn: '2. AI OCR & Dynamic Metadata Form',
            titleHi: '2. AI OCR और मेटाडेटा फ़ॉर्म',
            contentEn: 'Select the Category (e.g. Property Tax, Mutation). Click "Run OCR" to auto-extract Punjabi & English fields!',
            contentHi: 'कैटेगरी चुनें (जैसे प्रॉपर्टी टैक्स, इंतकाल)। "Run OCR" पर क्लिक करते ही पंजाबी और अंग्रेज़ी जानकारी अपने आप भर जाएगी!',
            placement: 'right',
            roleBadgeEn: 'Maker Step 3 of 5',
            roleBadgeHi: 'मेकर चरण 3 / 5',
            route: '/documents/metadata-entry',
            actionHintEn: 'Review extracted Property ID, Block, and Owner Name before submitting.',
            actionHintHi: 'प्रॉपर्टी आईडी, ब्लॉक नंबर और मालिक का नाम सबमिट करने से पहले जाँच लें।',
          },
          {
            targetSelector: '[data-tour="nav-guidelines"]',
            titleEn: '3. Scan Quality Guidelines',
            contentEn: 'Refer to scanning standards: proper orientation (no upside-down pages), clean contrast, and unskewed Gurmukhi text.',
            titleHi: '3. स्कैन गुणवत्ता दिशानिर्देश',
            contentHi: 'स्कैनिंग नियम देखें: पेज उल्टा न हो, लिखावट स्पष्ट हो ताकि OCR पंजाबी टेक्स्ट सही पढ़ सके।',
            placement: 'right',
            roleBadgeEn: 'Maker Step 4 of 5',
            roleBadgeHi: 'मेकर चरण 4 / 5',
            route: '/documents/guidelines',
            actionHintEn: 'Prevents document rejections by the Checker team.',
            actionHintHi: 'इससे चेकर द्वारा फाइल रिजेक्ट होने से बचेगी।',
          },
          {
            targetSelector: '[data-tour="nav-documents"]',
            titleEn: '4. Document Directory & Status Tracker',
            titleHi: '4. दस्तावेज़ स्टेटस और डायरेक्टरी',
            contentEn: 'Monitor your submitted documents. Check if any file was returned with Checker remarks for re-indexing.',
            contentHi: 'अपने सबमिट किए गए दस्तावेज़ों का स्टेटस ट्रैक करें। अगर किसी फाइल में चेकर का रिमार्क आया हो तो उसे यहाँ सुधारें।',
            placement: 'right',
            roleBadgeEn: 'Maker Step 5 of 5',
            roleBadgeHi: 'मेकर चरण 5 / 5',
            route: '/documents',
            actionHintEn: 'Filter by "Returned / Rejected" to quickly fix flagged records.',
            actionHintHi: '"Rejected / Returned" फ़िल्टर लगाकर तुरंत सुधार करें।',
          },
        ];

      case 'checker':
        return [
          {
            targetSelector: '[data-tour="topbar-user"]',
            titleEn: 'Welcome, Verification Checker!',
            titleHi: 'स्वागत है, सत्यापन चेकर अधिकारी!',
            contentEn: 'Your role provides Quality Assurance (QA). You inspect uploaded documents against entered metadata before final departmental sanction.',
            contentHi: 'आपका काम अपलोड किए गए दस्तावेज़ और भरी गई जानकारी का मिलान करके 100% सही सत्यापन सुनिश्चित करना है।',
            placement: 'bottom',
            roleBadgeEn: 'Checker Step 1 of 4',
            roleBadgeHi: 'चेकर चरण 1 / 4',
            actionHintEn: 'Ensure zero-error compliance on project and property records.',
            actionHintHi: 'दस्तावेज़ रिकॉर्ड में बिना किसी त्रुटि के सत्यापन सुनिश्चित करें।',
          },
          {
            targetSelector: '[data-tour="nav-agency-checker"]',
            titleEn: '1. Agency Checker Queue',
            titleHi: '1. एजेंसी चेकर कतार',
            contentEn: 'Review first-tier scanned batches. Inspect split-screen PDF preview side-by-side with Maker metadata.',
            contentHi: 'स्कैन किए गए बैच की प्राथमिक जाँच करें। बाएँ हाथ पर असली PDF और दाएँ हाथ पर भरी गई जानकारी का मिलान करें।',
            placement: 'right',
            roleBadgeEn: 'Checker Step 2 of 4',
            roleBadgeHi: 'चेकर चरण 2 / 4',
            route: '/workflow/agency-checker',
            actionHintEn: 'Verify Property ID, Owner Name, Block Number, and Assessment Year.',
            actionHintHi: 'प्रॉपर्टी आईडी, मालिक का नाम, ब्लॉक और निर्धारण वर्ष सत्यापित करें।',
          },
          {
            targetSelector: '[data-tour="nav-dept-checker"]',
            titleEn: '2. Department Verification Queue',
            titleHi: '2. विभागीय सत्यापन कतार',
            contentEn: 'Official departmental sanction stage. Approve documents to archive permanently or return with specific remarks.',
            contentHi: 'अंतिम विभागीय मंज़ूरी चरण। दस्तावेज़ को स्वीकृत करके डिजिटल रिकॉर्ड में लॉक करें या कारण लिखकर लौटाएं।',
            placement: 'right',
            roleBadgeEn: 'Checker Step 3 of 4',
            roleBadgeHi: 'चेकर चरण 3 / 4',
            route: '/workflow/department-checker',
            actionHintEn: 'Documents approved here are digitally locked into official records.',
            actionHintHi: 'यहाँ स्वीकृत दस्तावेज़ स्थायी रूप से डिजिटल अभिलेखागार में सुरक्षित हो जाते हैं।',
          },
          {
            targetSelector: '[data-tour="nav-documents"]',
            titleEn: '3. Full Audit Trail & Search',
            titleHi: '3. संपूर्ण ऑडिट ट्रेल व खोज',
            contentEn: 'Search any historic file by barcode, property ID, or owner name with complete timeline logs.',
            contentHi: 'बारकोड, प्रॉपर्टी आईडी या नाम से पुराना रिकॉर्ड खोजें और देखें कि किसने कब स्कैन, इंडेक्स या स्वीकृत किया।',
            placement: 'right',
            roleBadgeEn: 'Checker Step 4 of 4',
            roleBadgeHi: 'चेकर चरण 4 / 4',
            route: '/documents',
            actionHintEn: 'See who uploaded, who indexed, and who approved each document.',
            actionHintHi: 'पूरा इतिहास और समय-सारणी उपलब्ध है।',
          },
        ];

      case 'supervisor':
        return [
          {
            targetSelector: '[data-tour="topbar-user"]',
            titleEn: 'Welcome, Supervisor & Admin!',
            titleHi: 'स्वागत है, सुपरवाइज़र और एडमिन!',
            contentEn: 'Your role oversees physical file receiving, batch workload distribution, quality monitoring, and official reports.',
            contentHi: 'आपका काम भौतिक फाइलों की प्राप्ति, बैच आवंटन, गुणवत्ता निगरानी और दैनिक रिपोर्ट तैयार करना है।',
            placement: 'bottom',
            roleBadgeEn: 'Supervisor Step 1 of 5',
            roleBadgeHi: 'सुपरवाइज़र चरण 1 / 5',
            actionHintEn: 'Monitor team throughput and SLA compliance across project zones.',
            actionHintHi: 'ज़ोन के अनुसार टीम की कार्यक्षमता और लक्ष्य ट्रैक करें।',
          },
          {
            targetSelector: '[data-tour="nav-supervisor-indexing"]',
            titleEn: '1. Document Receiving & Physical Inward',
            titleHi: '1. भौतिक फ़ाइल प्राप्ति (इनवर्ड)',
            contentEn: 'Log incoming physical files and dispatch registers from Nahar Developers branch offices. Assign barcode batch identifiers.',
            contentHi: 'ज़ोनल कार्यालयों से आने वाली फाइलों का ब्योरा दर्ज करें और प्रत्येक बॉक्स के लिए बारकोड बैच जारी करें।',
            placement: 'right',
            roleBadgeEn: 'Supervisor Step 2 of 5',
            roleBadgeHi: 'सुपरवाइज़र चरण 2 / 5',
            route: '/supervisor/indexing',
            actionHintEn: 'Guarantees physical file traceability from receipt to digital vault.',
            actionHintHi: 'फाइल खोने का कोई जोखिम नहीं रहता।',
          },
          {
            targetSelector: '[data-tour="nav-dept-admin"]',
            titleEn: '2. Department Allocation Queue',
            titleHi: '2. विभागीय कार्य आवंटन',
            contentEn: 'Route pending batches to designated Department Checkers and HoDs for specialized verification.',
            contentHi: 'पेंडिंग फाइलों को संबंधित विभाग के चेकर या विभागाध्यक्ष को आवंटित करें।',
            placement: 'right',
            roleBadgeEn: 'Supervisor Step 3 of 5',
            roleBadgeHi: 'सुपरवाइज़र चरण 3 / 5',
            route: '/workflow/department-admin',
            actionHintEn: 'Balance workload evenly across active verification officers.',
            actionHintHi: 'अधिकारियों के बीच कार्यभार संतुलित रखें।',
          },
          {
            targetSelector: '[data-tour="nav-reports"]',
            titleEn: '3. Analytics, DPR & Excel Exports',
            titleHi: '3. दैनिक प्रगति रिपोर्ट (DPR) व एक्सेल',
            contentEn: 'Generate Daily Progress Reports (DPR), scanning throughput by operator, and zone-wise rejection statistics.',
            contentHi: 'दैनिक प्रगति रिपोर्ट (DPR), ऑपरेटर की स्कैनिंग स्पीड और रिजेक्शन दर की रिपोर्ट एक्सेल/PDF में डाउनलोड करें।',
            placement: 'right',
            roleBadgeEn: 'Supervisor Step 4 of 5',
            roleBadgeHi: 'सुपरवाइज़र चरण 4 / 5',
            route: '/reports',
            actionHintEn: 'Export official compliance reports for senior management review.',
            actionHintHi: 'उच्चाधिकारियों के समक्ष प्रस्तुत करने योग्य रिपोर्ट।',
          },
          {
            targetSelector: '[data-tour="nav-attendance"]',
            titleEn: '4. Operator Attendance & Station Tracking',
            titleHi: '4. ऑपरेटर उपस्थिति व कार्य लॉग',
            contentEn: 'Track operator clock-ins, active workstations, and pages scanned per shift.',
            contentHi: 'ऑपरेटरों की दैनिक उपस्थिति, सक्रिय कंप्यूटर स्टेशन और प्रति शिफ्ट स्कैन किए गए पेजों की संख्या ट्रैक करें।',
            placement: 'right',
            roleBadgeEn: 'Supervisor Step 5 of 5',
            roleBadgeHi: 'सुपरवाइज़र चरण 5 / 5',
            route: '/attendance',
            actionHintEn: 'Verify daily vendor staffing compliance.',
            actionHintHi: 'वेंडर मैनपावर अनुबंध अनुपालन सुनिश्चित करें।',
          },
        ];

      default:
        return [
          {
            targetSelector: '[data-tour="topbar-user"]',
            titleEn: 'Nahar Developers DMS Workspace',
            titleHi: 'नाहर डेवलपर्स DMS कार्यक्षेत्र',
            contentEn: 'Official Document Management & Archival System for Nahar Developers.',
            contentHi: 'नाहर डेवलपर्स का आधिकारिक दस्तावेज़ प्रबंधन एवं डिजिटल अभिलेखागार सिस्टम।',
            placement: 'bottom',
            roleBadgeEn: 'System Overview',
            roleBadgeHi: 'सिस्टम परिचय',
            actionHintEn: 'Click Guide anytime to open the full interactive user manual.',
            actionHintHi: 'पूरा मैनुअल खोलने के लिए कभी भी गाइड बटन पर क्लिक करें।',
          },
          {
            targetSelector: '[data-tour="nav-documents"]',
            titleEn: 'Digital Document Repository',
            titleHi: 'डिजिटल दस्तावेज़ रिपॉजिटरी',
            contentEn: 'Browse, search, and access all digitized records with multi-criteria filtering.',
            contentHi: 'डिजिटाइज़ किए गए सभी रिकॉर्ड खोजें और डाउनलोड करें।',
            placement: 'right',
            roleBadgeEn: 'Core Repository',
            roleBadgeHi: 'मुख्य डायरेक्टरी',
            route: '/documents',
          },
          {
            targetSelector: '[data-tour="topbar-guide"]',
            titleEn: 'Interactive Help & User Manual',
            titleHi: 'इंटरएक्टिव गाइड और ऑडियो सहायता',
            contentEn: 'Access role-specific guidelines, keyboard shortcuts, and FAQs anytime by clicking this button.',
            contentHi: 'किसी भी समय इस बटन पर क्लिक करके हिंदी या अंग्रेज़ी में पूरी गाइड और ऑडियो सहायता पाएं।',
            placement: 'bottom',
            roleBadgeEn: 'Always Available',
            roleBadgeHi: 'सदा उपलब्ध',
          },
        ];
    }
  }
}
