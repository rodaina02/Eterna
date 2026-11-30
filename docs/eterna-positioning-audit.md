# Eterna Positioning & Website Audit

Date: 7 October 2026

Repository: `C:/Projects/Eterna`

Current branch/commit: `main` @ `473bf5f` (`small fix`, 7 October 2026)

This audit inspects the website as implemented. No application code, content, styling, or routing was changed. Findings come from the Razor pages, content catalogs, navigation, configuration, assets, and existing tests. The site was not launched in a browser for this pass.

Positioning used as the standard, and not rewritten here:

> Eterna is a software & AI engineering studio that builds, improves, and automates the systems behind growing businesses.

Slogan under consideration elsewhere: “Building Intelligent Solutions.” The live site does not use that line.

---

## Overall Status

The public site is a finished, indexable marketing site with seven primary pages, a working contact form, real client names, and a consistent visual system. It is not a placeholder brochure.

It does not yet communicate the finalized position.

The live identity is **“Building Intelligent Legacies”** — a software and AI solutions company for **modern enterprises**. The proof on `/work` is website rebuilds, redesigns, migration, and hosting for commerce, fashion, home, and two in-development brand sites. AI, agents, orchestration, integrations, Shopify, WordPress, and agency engineering capacity are either claimed without evidence or absent.

A skeptical buyer would meet a polished creative-technology brand, then discover a web studio. Those two readings do not add up to a software and AI engineering studio.

---

## Executive Verdict

**PARTIALLY.**

If Eterna launched today, the website would not credibly position the company as the studio just defined.

What is already in place:

- The name Eterna is consistent.
- A three-part offer exists and is close to the three pillars in structure: software, intelligence inside systems, and agents.
- Selected client work is real, named, and partly linked to live sites.
- The contact path exists and is repeated.

What fails the position:

- The slogan, category, and audience are different words: “Legacies,” “solutions company,” “modern enterprises.”
- Growing businesses are not named. Digital agencies are not addressed anywhere.
- Immediate commercial work (custom software, Shopify, WordPress, integrations, automation, AI workflows) is not the offer a visitor can buy. The public offer is an abstract capability catalog, with AI agents presented as an equal current practice.
- The portfolio answers “websites we have redesigned,” not “systems we have built, improved, or automated.”
- Enterprise and AI language runs ahead of anything the work can support.

The smallest correction is a messaging and information-architecture pass on the pages that already exist. The site does not need more pages to look bigger.

---

## Current Route Inventory

Discovered from `@page` directives and `NavigationCatalog`. There are no service detail routes and no project detail routes. Unknown paths such as `/services/software-systems` return the 404 page.

| Path | Page | Purpose | Status | In public nav | Role | Supports new position | Action |
|------|------|---------|--------|---------------|------|------------------------|--------|
| `/` | Home | Brand film, practices, stack, work, industries, governance, inquiry | Implemented, indexable | Logo links home. Not a nav item. | Core | Partially. Structure is useful. Message and proof conflict. | CHANGE |
| `/work` | Work | Six client engagements, on-page anchors | Implemented, indexable | Header, footer, mobile overlay | Core | Partially. Honest about website work. Framed as digital products and AI. | CHANGE |
| `/services` | Services | Three practices, capability lists, delivery process | Implemented, indexable | Header, footer, mobile overlay | Core | Partially. The three-layer idea is the right skeleton. The layer contents overclaim. | CHANGE |
| `/about` | About | Manifesto: vision, mission, values, logo, governance, legacy | Implemented, indexable | Header, footer, mobile overlay | Core, currently a brand essay | Weak. Category and audience are the old position. | CHANGE |
| `/contact` | Contact | Project form plus phone, email, social | Implemented, indexable | Header, footer, mobile overlay, header button | Core | Partially. The form works as a next step. Service choices and identity do not match the offer. | CHANGE |
| `/technologies` | Technologies | Stack and capability list | Implemented, indexable. No `noindex`. | Header, footer, mobile overlay | Supporting, currently primary nav | Weak. Reads as “tools I know,” including unproven AI items. | MERGE into Services as a short stack note, or DEFER out of primary nav |
| `/industries` | Industries | Same six clients regrouped by market | Implemented, indexable. No `noindex`. | Header, footer, mobile overlay | Unnecessary as its own destination | Weak. Honest about portfolio markets, redundant with Work, and it makes the studio look broader than the work. | MERGE into Work, then REMOVE from primary nav |
| `/privacy` | Privacy | Legal placeholder | Public, `noindex, nofollow`, footer-linked | Footer only | Required supporting page | No | CHANGE before any public inquiry collection |
| `/design-system` | Design system | Internal visual foundation | Public URL, `noindex, nofollow`, not linked, not in sitemap | No | Unnecessary for visitors | No | DEFER. Leave unlinked. |
| `/Error` | Server error | Generic failure page | Implemented, `noindex` | No | System | Neutral | KEEP |
| `/StatusCode` | 404 / 429 / other | Sanitized status page | Implemented, `noindex` | No | System | Neutral | KEEP |
| `/robots.txt` | Robots | `Allow: /` plus sitemap URL | Implemented | No | System | Neutral | KEEP. Set a canonical host before launch. |
| `/sitemap.xml` | Sitemap | `/`, `/about`, `/services`, `/work`, `/technologies`, `/industries`, `/contact` | Implemented | No | System | Lists two pages that should leave the primary IA | CHANGE the list when IA changes |
| `/health` | Health check | Process health | Implemented, not a marketing page | No | System | Neutral | KEEP |

No breadcrumbs exist.

Orphaned public URL: `/design-system`.

Legacy behavior: `PlaceholderPage` still forces `noindex` and the sentence “This page is a structural placeholder,” but Technologies and Industries no longer use it. They are full pages and are in the sitemap. Privacy still renders placeholder copy, including the visible label “Internal placeholder.”

---

## Homepage Audit

Source: `Pages/Index.cshtml`, `Content/HomeContent.cs`, `Pages/Index.cshtml.cs`.

Document title: “Eterna — Software, AI & Intelligent Systems.”

Meta description: “Eterna is a software and AI solutions company building durable digital products and intelligent systems for modern enterprises.”

### Hero

| Element | Current content |
|---------|-----------------|
| Meta label | Software · AI · Systems |
| Headline | Building / Intelligent / Legacies. |
| Supporting text | Software, AI and intelligent systems designed to move businesses forward. |
| In-hero action | “Index,” linking to `#statement` |
| Header action | “Start a project,” linking to `/contact` |
| Visual | Full-viewport black field, animated Eterna mark, drawing wipes, a persistent animated line system, chapter counter `01 / 14` |

**Within five seconds** a first-time visitor gets a premium logo, the words Software, AI, and Systems, and the phrase “Building Intelligent Legacies.” They do not get a category, a customer, a commercial offer, or proof.

**Still unclear:** what Eterna builds, for whom, whether this is a product company or a services studio, what “legacy” means commercially, and what to do besides watch the page. “Index” does not say what happens next.

### First impression

If a potential client lands here for the first time, they would think Eterna is a **premium, abstract AI-and-software brand** — closer to a creative technology studio selling a philosophy than to an engineering practice that builds and fixes business systems.

They would not think “web design agency” from the hero alone. They also would not think “software engineering studio for growing businesses,” and they would not think “technical partner for agencies.”

After they reach Selected work, the reading changes: **a high-end website studio for fashion and home brands that talks like an enterprise AI company.** That second reading is the one the proof supports. The gap between the two readings is the main commercial problem.

### Homepage hierarchy

The page is fourteen chapters. Work is chapter 09. The inquiry form is inside chapter 13.

| # | Section | Purpose | Message it sends | Supports position | Too generic | Too technical | Unnecessary | Action |
|---|---------|---------|------------------|-------------------|-------------|---------------|-------------|--------|
| 01 | Hero | Identify the brand | Poetic AI/software legacy brand | No. Wrong slogan and no audience. | Yes | No | The film is. The identification is not. | CHANGE |
| 02 | Philosophy | State a belief | Technology should amplify human potential | Weak. It is a value, not an offer. | Yes | No | As the first content after the hero, yes. | REMOVE from home. Optional short line on About. |
| 03 | Human-centric AI | Principle plus editorial photo | Human + AI, strategy + engineering, an index of verbs (Augment, Collaborate, Decide, Automate, Observe, Control) | Weak | Yes | Mild | The photo and verb index do not help a buyer. | REMOVE from home |
| 04 | Three practices | Name the offer | Enterprise software systems; intelligent AI integration; AI agents and orchestration | The skeleton yes. “Enterprise” and equal weight on agents, no. | The descriptions are abstract | Agents language is ahead of proof | No | CHANGE |
| 05 | Services | Expand the three practices | Capability lists: websites, mobile, e-commerce, RAG, domain-tuned LLMs, micro-agent pipelines, AI Ops | Partially | Several labels are vague (“smart features”) | Yes, for the buyer this site needs | The duplicate of section 04 is. | CHANGE. One services block, not two. |
| 06 | Why Eterna | Differentiate | Focused excellence, AI-native architecture, human-centered design, strategic partnership as a “digital journey” | No. None of this is evidence. | Yes | “AI-native” overclaims | Yes, until it can say something specific | REMOVE or replace with a factual distinction |
| 07 | Process | Show delivery | Strategy, design, architecture, development, AI integration, launch and growth, then “Evolve” | A short process can help. “Digital journey” and a mandatory AI stage do not. | Yes | No | The sixth “Evolve” beat is decoration | CHANGE. Shorten. |
| 08 | The ecosystem | Show stack | C#, ASP.NET, SQL, LLMs, RAG, agents, MCP, Docker, GitHub Actions | A quiet stack supports engineering credibility. A homepage chapter titled like a platform does not. | No | Yes | As a homepage chapter, yes | MERGE into a short note or Technologies if that page survives |
| 09 | Selected work | Proof | Six logos, industries, link to `/work` | This is the credibility. It currently proves website work. | The label “Selected work” is fine | No | No | KEEP and CHANGE the frame so it matches the work |
| 10 | Industries | Show markets | Real estate, healthcare, e-commerce, retail, fashion, sports, professional services | No. Three of these markets have no work behind them. | Yes | No | Yes | REMOVE from home |
| 11 | Governance | Responsible AI stance | Responsibility, transparency, explainability, accountability, privacy, auditability, human oversight | Useful later, as a qualifier on AI work | Corporate | Mild | On the homepage, before any AI proof, yes | REMOVE from home. Keep a shorter version only if AI stays visible. |
| 12 | Who is Eterna | Studio introduction | “Software and AI Solutions company” for “modern enterprises” | No. Wrong category and audience. | Yes | No | Repeats About | CHANGE to one factual sentence |
| 13 | Close + form | Convert | “Build your Intelligent Legacy.” Then a full inquiry form. | The form yes. The slogan no. | The slogan is theatrical | No | The slogan lockup is | CHANGE the close. KEEP one inquiry form. |
| 14 | Footer | Repeat nav and contact facts | Slogan lockup, statement, links, phone, Gmail, unlinked `@eterna.tec` | Navigation yes. Statement no. | The statement is the old category | No | No | CHANGE the statement |

### CTA analysis

| CTA | Where | What the visitor expects | Assessment |
|-----|-------|--------------------------|------------|
| Start a project | Header, mobile overlay | A contact page | Clear. This is the real primary action. |
| Index | Hero | Unclear. It scrolls to the philosophy statement. | Cryptic. It competes with the header button and does not start a project. |
| Software systems / AI integration / Agents & automation | Pillars and services | The matching block on `/services` | Clear as navigation. The destination is still a capability list. |
| All work | Work section | `/work` | Clear |
| Explore contexts | Industries | `/industries` | Vague label for a page that repeats Work |
| Explore Eterna | About teaser | `/about` | Leads into the manifesto |
| Start a conversation | Homepage form submit | Form posts to `/contact` | The fields are understandable. Response time is not stated. If email is not configured, the visitor is told the submission could not be completed. |
| Start a project | End of Services, Work, Technologies, Industries, About | `/contact` | Consistent and clear |

There are not dozens of competing offers. There are two competing intentions: watch the film (“Index”) and start a project. The commercial action is visible in the header and absent from the hero. A prospect who only reads the first screen does not know the next step. A prospect who uses the header does: they land on a form.

The form asks for name, company, email, phone, service, budget, and message. Service choices are Website, Mobile Application, Software System, AI Integration, AI Agent, Automation, Other. Shopify, WordPress, and integrations are not choices.

---

## Messaging Audit

### Brand clarity

| Idea | Communicated? | Where it shows up | Gap |
|------|----------------|-------------------|-----|
| Eterna | Yes | Name, mark, titles | Clear |
| Software & AI engineering studio | No | Copy says “Software and AI Solutions company” | Category is a solutions company, not an engineering studio |
| Growing businesses | No | “Modern enterprises,” “businesses” in the abstract | The customer is unnamed |
| Agency support | No | “Strategic partnership” means a client journey, not agency capacity | Primary audience is missing |
| Systems | Partially | “System behind the experience,” “software systems” | “System” is used as atmosphere. It rarely means a business system with a job. |
| Automation | Weak | A capability line, a form option, “workflow automation” | No picture of what gets automated |
| AI | Loud | Hero, practices, about, technologies, governance, work-page meta | Present as identity. Not present as evidenced work. |

The slogan in configuration, schema, footer lockup, and hero is **“Building Intelligent Legacies.”** The finalized slogan “Building Intelligent Solutions” does not appear.

### Differentiation

The site tries to differentiate through philosophy (human amplification, control, legacy) and through a narrow three-practice diagram. It does not differentiate through a specific customer, a specific kind of system, or a specific result.

Problematic generic or theatrical language currently on the site:

- Building Intelligent Legacies
- designed to move businesses forward
- durable digital products
- intelligent systems for modern enterprises
- Technology should not replace human potential. It should amplify it.
- Human-centered design
- Focused excellence
- AI-native architecture
- Strategic partnership mindset
- digital journey
- End-to-end technology for your digital journey
- Launch & growth
- Redefining the future with intelligent software and AI agents that empower, transform, and endure
- cutting-edge websites and mobile applications that help businesses thrive
- systems that think, act, and evolve alongside humans
- We thrive in uncertainty and turn challenges into growth
- We take risks, think differently, and lead with creativity
- creating impact that lives beyond us
- empowers and amplifies human potential
- building intelligent legacies
- digital transformation (Nabila Hayel summary)
- emerging digital experiences
- premium web experiences
- advanced UX
- Smart features
- From digital foundations to systems that act

“Innovative solutions,” “seamless experiences,” “bespoke,” and “future-ready” are not the site’s pet phrases. The actual problem is manifesto language: legacy, endure, redefine, empower, amplify, journey.

### Credibility

**Supported by what is on the site**

- Named clients: CUDDS, Nabila Hayel, ATIIQ, IRON GRIP, Reehan Bahaa, AfterTale.
- Live sites for CUDDS, Nabila Hayel, ATIIQ, and Reehan Bahaa.
- Specific website tasks: bug fixing, structure rebuild, redesign, migration, hosting, server management, domain hosting, health checkups, recreation, UI/UX, and two builds marked “In development.”
- A real phone number and email.
- The public site itself is a custom ASP.NET Core application, which is quiet evidence of engineering craft. It is not client proof.

**Exaggerated or ahead of evidence**

- “Modern enterprises” and pillar title “Enterprise software systems.”
- Machine learning models, domain-tuned LLMs, RAG search, conversational UIs, micro-agent pipelines, AI Ops and monitoring, presented as current practices.
- Work page meta includes “AI.” No project mentions AI.
- Homepage industries include real estate, healthcare, and professional services. Nothing in the portfolio is those markets.
- Mission claim of leading a shift into AI agent development.
- “Data Analytics” and “Cloud infrastructure” as offered practices with no engagement behind them.
- Mobile applications as a repeated offer with no mobile work shown.

**Enterprise language that is premature**

“Modern enterprises,” “enterprise software systems,” governance language (explainability, auditability, accountability) written as if Eterna already operates regulated intelligent systems, and “AI Ops & Monitoring.”

**AI claims that overstate the track record**

Any sentence that makes agents, orchestration, RAG, or domain-tuned models sound like completed client work. The repository shows those phrases as marketing copy only.

The site does not invent revenue, headcount, years, or percentages. That restraint should stay.

### Tone

| Quality | Assessment |
|---------|------------|
| Premium | Yes, in type, color, and pacing |
| Credible | Only where it describes actual website tasks |
| Technical | In the stack and AI vocabulary, not in the client stories |
| Mature | The craft is mature. The claims are not. |
| Confident | Yes, often without a fact underneath |
| Generic | The values, vision, and “why Eterna” lines are |
| Overly corporate | Governance, “enterprises,” “accountability” |
| Overly startup-like | Vision and values: redefine, thrive in uncertainty, take risks |
| Overly dramatic | Legacies, endure, amplify, systems that think and evolve |

A buyer hears a brand film. An engineer hears a stack list. Neither hears a studio that will take an existing system and make it work.

---

## Service Audit

Nothing on the site states who a service is for. Every item below is for an implied general client.

The commercial list a visitor can actually parse is the three practices plus the contact-form options. Shopify, WordPress, and integrations are not public services.

| Service as presented | What it is | Commercially understandable | Supports position | Too broad | Redundant | Capability vs offer | Homepage | Secondary | Leave public messaging |
|----------------------|------------|-----------------------------|-------------------|-----------|-----------|---------------------|----------|-----------|------------------------|
| Web & mobile applications | Combined claim | Weak. Two offers in one line. | Web apps yes. Mobile is unproven. | Yes | With “responsive websites” | Capability | Yes | Mobile should be secondary only with proof | Web applications can stay. Mobile should not lead. |
| Responsive websites | Marketing sites | Yes, and it matches the work | Partial. True, and it pulls the studio toward “web agency” if it leads. | No | With web applications and e-commerce | Offer, under-specified | Yes | Yes, as website engineering, not as the identity | Keep, demote under Software Systems |
| E-commerce | Online shops | Yes | Yes, as one software offer | Mild | With websites | Offer | Yes | Yes | Keep, tied to the real projects |
| Backend APIs | APIs | Understandable to a technical buyer | Yes | No | With “software systems” | Capability | Yes | It can stay inside Software Systems | Keep |
| Cloud infrastructure | Hosting and ops, unnamed platforms | Vague | Partial | Yes | With DevOps | Capability | Yes | Yes | Keep only at the level the Nabila hosting work supports |
| DevOps & Maintenance | Ongoing care | Vague | Partial. Nabila’s stewardship is the evidence. | Yes | With cloud | Capability | Yes | Yes | Keep as care of existing systems, not as a platform practice |
| Data Analytics | Analytics | No scope | Inflates Intelligent Integration into a data practice | Yes | With smart features | Capability with no work | Yes | No | Remove from public offers until a real engagement exists |
| Machine Learning Models | Custom models | Sounds like a lab | No evidence | Yes | With LLMs | Capability | Yes | No | Remove from public offers |
| Smart features | Undefined product features | No | Vague | Yes | With the AI list | Empty label | Yes | No | Remove |
| Conversational UIs | Chat interfaces | Understandable, and it is the “chatbot agency” risk | Unsupported | Mild | With agents | Capability | Yes | No, until a shipped example exists | Remove from the lead offer |
| RAG search | Retrieval over private data | Only to a technical buyer | Relevant to the long-term specialty, not to current proof | No | With LLMs | Capability | Yes | Not as a homepage line | Demote. Do not present as a proven service. |
| Workflow automation | Automating a process | The words are clear. The work is not described. | Yes, this is pillar 2 and the commercial “automation” offer | Yes, because nothing is specified | With agents | Closer to an offer, still undefined | Yes | It should become a real offer, not sit as item 06 | Change into a concrete offer. Do not leave it as a bullet. |
| Domain-tuned LLMs | Fine-tuned or heavily adapted models | Over-specific and easy to disbelieve | Overclaims the long-term specialty | No | With LLMs and RAG | Capability | Yes | No | Remove |
| Task-specific agents | Agents that do a defined job | Abstract | This is the long-term specialty, presented as current | Yes | With pipelines | Capability | Yes, equal to software | Supporting, not equal, until there is work | Demote |
| Micro-agent pipelines | Multi-agent plumbing | Jargon | No evidence | Yes | With agents | Capability | Yes | No | Remove |
| Human-in-the-loop controls | People remain in charge | Principle, not a service | Good as a constraint on AI work | No | With governance | Principle | Yes, as a capability | As a principle | Keep the idea. Stop selling it as a line item. |
| Audit trails | Records of what a system did | Principle | Same | No | With governance | Principle | Yes | As a principle | Same |
| AI Ops & Monitoring | Operating AI in production | Enterprise claim | No evidence | Yes | With DevOps | Capability | Yes | No | Remove |
| Website (form) | Contact option | Yes | Matches the work | Mild | With the services list | Offer | Form only | — | Keep and align with the services language |
| Mobile Application (form) | Contact option | Yes | Unproven | No | With the services list | Offer | Form only | — | Remove from the lead form until proof exists |
| Software System (form) | Contact option | Barely. A buyer does not know what they would receive. | Yes, if explained | Yes | — | Offer-shaped, undefined | Form only | — | Change the label so it says what gets built |
| AI Integration (form) | Contact option | Partial | Yes, as pillar 2 | Yes | — | Offer | Form only | — | Keep only with a plain explanation |
| AI Agent (form) | Contact option | Partial | Long-term specialty sold as a current menu item | Yes | With automation | Offer | Form only | — | Demote |
| Automation (form) | Contact option | The word is clear. The scope is not. | Yes | Yes | With AI integration | Offer | Form only | — | Keep and explain with examples of operational work |
| Other (form) | Escape hatch | Yes | Neutral | — | — | — | Form only | — | Keep |

**Specific diagnoses**

- **Web development.** Present as websites, web apps, and e-commerce. It is the only offer the portfolio proves. If it remains the headline, Eterna reads as a web studio. It belongs inside Software Systems, described as building and improving sites and web applications, not as the brand.
- **Mobile.** Repeated on the homepage, services, about, and the form. No mobile project is shown. It makes the studio look broader than it is.
- **UI/UX.** About lists “advanced UX” and “premium web experiences.” Reehan Bahaa is a redesign and UI/UX pass. Technologies lists UI/UX as a capability. Combined with the editorial photography, this is the strongest “design agency” signal. UI work can stay as part of website engineering. It should not be a practice.
- **Backend / cloud.** Named. The only operational evidence is Nabila Hayel’s hosting and server care, plus this website’s own stack. Credible as engineering range. Not credible as an enterprise cloud practice.
- **AI.** A co-equal identity. See the AI section.
- **Data / analytics.** A listed capability with no story. It widens the studio into a field it does not show.
- **Shopify.** Not mentioned. If this is current commercial work, the site hides the thing many buyers will search for. If it is not current work, it should not be added as a new claim.
- **WordPress.** Not mentioned. Same rule.
- **Integrations.** Not a named service. “APIs” and “connecting systems” are the closest language. A buyer who needs a store, CRM, or payment connection has to guess.
- **Automation.** A bullet and a form option. No workflow, trigger, or business result is described.
- **AI agents.** A full pillar, a form option, and the mission statement. No agent is shown.

The services page is a capability catalog. It is not a menu of engagements a growing business or an agency can buy.

---

## Pillar Alignment

The site already uses three numbered practices. The mapping is structural, not linguistic.

### 01 — Software Systems

| Question | Finding |
|----------|---------|
| Represented? | Yes |
| Where? | Homepage pillars and services, `/services#software-systems`, technologies “engineering foundations,” most of `/work` |
| How clearly? | The title is clear. The first public title is “Enterprise software systems.” The body is “Web, mobile, APIs and infrastructure built to hold under use.” |
| Evidence | Strong for websites, rebuilds, redesigns, migration, hosting. Absent for business software, internal tools, and integrations as delivered projects. |
| Language | “Enterprise,” “infrastructure,” and “mobile” pull away from the pillar as defined. Integrations are missing. |
| Missing | Business software in plain language. Integrations. Improvement of existing systems as a first-class idea (the Work page actually has this, the Services page does not). Shopify and WordPress, if they are real current work. |

### 02 — Intelligent Integration

| Question | Finding |
|----------|---------|
| Represented? | Partly, under “Intelligent AI integration” |
| Where? | Homepage, `/services#ai-integration`, technologies “intelligent systems” |
| How clearly? | A technical buyer can see analytics, models, RAG, chat UI, automation, and tuned LLMs. A business owner cannot see “we connect AI to the system you already run.” |
| Evidence | None in the portfolio |
| Language | Lab vocabulary instead of operational integration |
| Missing | A plain description of connecting a model or automation to an existing website, shop, or internal tool. One credible example, or an honest statement that this is how new work is approached rather than a wall of techniques. |

### 03 — AI Workflows

| Question | Finding |
|----------|---------|
| Represented? | Partly, as “AI agents & orchestration” |
| Where? | Homepage pillar 03, `/services#ai-agents`, about mission, technologies list |
| How clearly? | Agents, pipelines, human-in-the-loop, audit trails, AI Ops. “Orchestration” appears in the pillar title. “Autonomous workflows” does not. |
| Evidence | None |
| Language | More advanced than pillar 02, and given equal weight |
| Missing | Any shipped workflow. Until that exists, this pillar has to read as direction and selected capability, not as a proven practice equal to the website work. |

### Structures that fight the pillars

- Primary nav puts Technologies and Industries beside Services, which sells breadth.
- Homepage sections 02, 03, 06, 10, and 11 sell a philosophy company and a multi-industry company.
- About’s practice list (premium web, mobile, advanced UX, decision-support) is a second, older offer.
- Contact options are a third offer.
- Work is organized by brand aesthetic, not by Software Systems, integration, or automation.
- “Workflow automation” sits in pillar 2 while agents sit in pillar 3, so automation has no single home.

---

## Target Customer Audit

### Growing businesses

The site never says “growing businesses.”

A growing Egyptian business that needs a site fixed, a shop rebuilt, or a system connected can recognize itself only after reading the Work page. The homepage speaks to an enterprise evaluating an AI partner. Budget is a free-text field, which is appropriate. Nothing speaks to a practical operating problem: orders, bookings, inventory, inquiries, reporting, a broken site, a manual process.

**Implied customer:** an enterprise or a luxury brand commissioning a digital flagship.

**Intended customer:** a growing business with a system to build or repair.

Those are different people.

### Digital agencies

No page says agency, studio partner, white-label, extra engineering capacity, or “we build under your client relationship.”

“Strategic partnership mindset” / “digital journey, not a single handover” describes a direct client engagement.

An agency owner scanning the nav sees Work, Services, Technologies, Industries, About, Contact. That is a full-service brand site, which can read as a competitor, not as capacity.

**Implied relationship:** Eterna replaces the client’s agency or is the agency.

**Intended relationship:** Eterna can also be the engineering team behind an agency.

### Startups

AfterTale is “business development & strategy” and an animated site in development. Vision and values use startup language (take risks, redefine the future). The site does not have a startup offer, pricing signal, or product-build story. Startups are an accidental audience, not a chosen one.

### Enterprise

Yes. The site over-positions here.

Evidence: “modern enterprises” in the default description, the homepage about block, and About; pillar title “Enterprise software systems”; governance written like an enterprise AI policy; “domain-tuned LLMs” and “AI Ops.”

The client list is independent brands, including fashion and home shops, not enterprise accounts. The over-position is in the adjectives, not in fake client logos.

### Mismatch

| | Intended | What the site implies | What the language does |
|--|----------|----------------------|------------------------|
| Buyer | Growing businesses; agencies that need engineers | Enterprises; luxury and fashion brands; someone buying an AI philosophy | “Enterprises,” “legacy,” “digital journey” |
| Job | Build, improve, integrate, automate systems | Commission a durable intelligent product, or a flagship website | Systems language without a system story |
| Proof | Engineering applied to business problems | Brand websites | Logos and task lists |
| Relationship | Studio or technical partner | Brand authority | Manifesto, mark explanation, values |

---

## Portfolio Audit

There are no separate case-study pages. All six live in `WorkContent.Clients` and render on `/work` and as cards on the homepage. Industries repeats them. The database seed mirrors the same six names and can override homepage card name and industry if the database is up. Services and technologies on the client records are empty arrays.

No project states a business problem in the client’s terms, a measured result, or a technology used on that project.

| Project | Description on the site | Type of work | Technologies shown | Business problem | Outcome | Real client work | Suitable to show | Credibility | Relevance to the new position |
|---------|-------------------------|--------------|--------------------|------------------|---------|------------------|------------------|-------------|-------------------------------|
| CUDDS | Entered an existing product, fixed underlying issues, rebuilt structure, redesigned the experience. Bedding / home / e-commerce. | Troubleshoot, rebuild, redesign | None | Implied: the existing site was broken and structurally weak | None. Live link `http://cudds.shop/` | Presented as real | Yes | Highest. It is “improve an existing system,” which matches the promise. | Strong for Software Systems and e-commerce. Not AI. |
| Nabila Hayel | Migration and redesign, then hosting, server management, domain, and health checkups. Luxury haute couture. | Migration, redesign, stewardship | None | Implied: the site needed to move and then be looked after | None. Live link `https://nabilahayel.com/` | Presented as real | Yes | High, because it shows ongoing responsibility. The words “digital transformation” cheapen it. | Strong for improving and operating an existing site. Closest thing to an ongoing technical relationship. |
| ATIIQ | Recreated the website, its design, and the digital experience. Handmade / home. | Recreation | None | None | None. Live link `https://atiiq.com/` | Presented as real | Yes, as a build | Medium. “Recreation” is thin. | E-commerce / website engineering only |
| IRON GRIP | Developing the website and shopping platform. Sports / athleisure. | New build, in development | None | None | None. No public URL. Status is labeled. | Presented as real, unfinished | Yes, if the status stays visible | Medium. Honest. It is not a completed case. | Future e-commerce proof. Not current proof. |
| Reehan Bahaa | Redesigned the website and enhanced the UI/UX. Fashion. | Redesign | None | None | None. Live link `https://reehanbahaa.com/` | Presented as real | Yes | Medium. Reads as design. | Weak for an engineering studio unless the structural work is told. |
| AfterTale | Developing an animated, creative website. Business development & strategy. | Creative front-end, in development | None | None | None. No public URL. Status is labeled. | Presented as real, unfinished | Risky. “Animated and creative” is the freelancer-portfolio signal. | Low for this position | Conflicts. It supports a creative-agency reading. |

### What the portfolio communicates

It communicates **“websites I have designed, fixed, and hosted for brands.”**

It does not communicate **“I solve business problems using engineering.”**

The task lists are factual, which is a strength. They stop at production tasks. They never say what changed for the business.

### Strongest pieces by theme

| Theme | Strongest current material | Gap |
|-------|----------------------------|-----|
| Software Systems | CUDDS rebuild; Nabila migration and stewardship | No internal tool, API, or business application |
| E-commerce | CUDDS, ATIIQ, Nabila, Reehan; Iron Grip later | No platform named, no commerce problem, no result |
| Integrations | Nothing | The word is not even in the project stories |
| AI | Nothing. The page meta still says AI. | Any AI claim on this page is unsupported |
| Automation | Nothing | — |
| Agency partnerships | Nothing | Direct-to-brand presentations only |

### Gaps

- A single project told as a business problem, what was built or changed, and what became true afterward.
- Any integration.
- Any automation or AI workflow.
- Any engagement delivered for or through an agency.
- Technologies per project. The stack page and the work page never meet.
- Screenshots of the work. Proof is logos plus external links.

---

## AI Positioning Audit

### How prominent AI is

AI is the identity, not a supporting capability.

It is in the hero meta, the hero sentence, the homepage title, the default meta description, two of the three practices, the “why” section, the process (stage 04 is always “AI integration”), the stack, governance, the about definition, the vision, the mission, the work-page keyword list, the technologies page, and the contact form.

A visitor who never opens Work would think Eterna is an AI company that also builds software.

### Claims being made

- Intelligent systems designed to move businesses forward.
- Intelligence designed into the system, not attached afterward.
- Analytics, models, and retrieval placed inside systems people already run.
- Domain-tuned LLMs, RAG search, conversational UIs, machine learning models.
- Task-specific agents, micro-agent pipelines, human-in-the-loop controls, audit trails, AI Ops.
- Systems that think, act, and evolve.
- Leading the shift into AI agent development.

### Are they substantiated?

No public project, metric, architecture, or screenshot substantiates any of them. The technologies page is careful in one sentence: tools are selected per project and are not all used at once. The homepage still presents the AI list as what Eterna does.

### Does Eterna look like an AI company?

Yes. The first half of the homepage is an AI company. The work page is not.

### Would that be credible?

No. A skeptical buyer will believe the work page. The AI language then reads as aspiration pasted on a web studio. That is more damaging than a quieter AI mention, because it asks to be judged as an AI practice and fails.

### Homepage role

AI should not be a major homepage element until there is something to show. It should be supporting evidence of where the engineering practice is going: integration and workflows, described in operational language, clearly behind the software work that exists.

Putting AI in the hero, in two of three equal pillars, in the process as a required stage, and in governance before any example is the wrong weight.

### Term check

| Term | On the site? | Assessment |
|------|----------------|------------|
| AI agents | Yes. Pillar, services, about mission, technologies, contact form. | Future specialty sold as a current product |
| AI automation | “AI Automation” in the homepage stack. “Workflow automation” and “intelligent automation” elsewhere. | Named, not explained |
| AI workflows | Not as a phrase. The third pillar is agents and orchestration. | The strategic name is missing |
| Orchestration | Yes, in the third pillar title | One word, no explanation, no proof |
| LLMs | Yes, homepage stack and technologies | Fine as a tool. “Domain-tuned LLMs” is a claim too far. |
| RAG | Yes, homepage and technologies | Same |
| Intelligent systems | Yes, repeatedly, including the title and meta description | Atmosphere |
| Autonomous workflows | No | Not claimed. Good. Do not add it without proof. |
| MCP | Homepage stack only. Not on the technologies page. | Insider tooling presented as a client-facing technology |

### Against current visible capability

What the site can honestly say: Eterna builds and repairs digital products, mostly websites and commerce experiences, and is organizing its engineering practice to include AI integration and controlled automation.

What it should not say yet: that clients already run Eterna agents, RAG search, tuned models, or AI operations.

---

## Technologies & Industries Audit

### `/technologies`

Useful to a technical buyer who already believes Eterna and wants to know the stack. Not useful to a business owner deciding whether to make contact.

It is a marketing page written as an editorial index of nouns. It distinguishes some rows as “Capability” versus “Technology,” which is more honest than the homepage. It still lists machine learning, LLMs, RAG, conversational interfaces, smart features, domain-tuned models, workflow automation, and AI agents in one block, with no project attached.

It creates breadth: Redis, RabbitMQ, MassTransit, observability, reverse-proxy architecture, GSAP. Some of that is how this website is built. A prospect cannot tell which tools have been used for clients.

It should not be primary navigation. A short stack note under Software Systems is enough for launch. A fuller page can wait.

Placeholder/`noindex` behavior is gone. The page is in the sitemap and has a unique title and description.

Homepage stack and this page disagree. Homepage includes .NET MAUI, MCP, and “cloud platforms.” This page includes Redis, RabbitMQ, MassTransit, and GSAP, and does not list MAUI or MCP.

### `/industries`

The page is more careful than the homepage. Its markets are commerce and retail, fashion and luxury, home and lifestyle, sports and athleisure, and creative and emerging brands. Each section points at the same clients as Work. Sports and AfterTale are explicitly unfinished.

It is a marketing rearrangement of the portfolio, not an industry practice. “One engineering mindset” is the only idea that serves the new position, and it does not need its own page.

It makes Eterna look like a multi-sector agency. Fashion, luxury, and “creative & emerging brands” reinforce the design-studio reading.

It should leave primary navigation. The useful client links already belong on Work.

Placeholder/`noindex` behavior is gone. The page is indexable.

The homepage industries list is a different, worse page: it adds real estate, healthcare, and professional services, which this page correctly does not claim.

### Target customer fit

Both pages speak to someone evaluating range. The target customer needs to know Eterna can build or repair their system. Range pages delay that and, in the AI block, oversell it.

---

## Information Architecture

### What exists

**Header and mobile overlay:** Work, Services, Technologies, Industries, About, Contact, plus “Start a project.”

**Footer:** the same six links, phone, email, social handle as plain text, privacy.

**Internal links:** pillars and service groups go to `/services` anchors. Work cards go to `/work` anchors. Industries link back to those anchors. Technologies intelligence flow links to the three service anchors. Every major page ends in a contact link except the contact page, which links home.

**No breadcrumbs.** No duplicate URLs for the same page. Industries is a content duplicate of Work. Homepage and `/contact` both render the inquiry form.

### Can a prospect move through the intended path?

| Step | What happens |
|------|----------------|
| Understand Eterna | Breaks in the hero. They learn a slogan, not the studio. About repeats the wrong category. |
| Understand capabilities | Partially works. Services is linked and has three anchors. The capabilities are not buyable offers, and Technologies/Industries add noise. |
| See proof | Works, late. Work is in the nav and is the most concrete page. Homepage proof is chapter 09, after the manifesto. |
| Decide credibility | Breaks. Proof shows websites. The rest of the site asks to be believed as an enterprise AI studio. There is no founder, team, result, or relevant case to resolve the conflict. |
| Contact | Works mechanically. Header, footer, and end-of-page links all reach a real form. |

The path breaks twice: at the first sentence, and again when proof contradicts that sentence.

Six primary items is too many for this stage. Technologies and Industries are the extra complexity. Work before Services is a reasonable choice only if the work supports the position. Today it teaches a different company, so leading the nav with Work currently undermines the AI-and-systems message rather than proving it.

---

## Visual Strategy

The visual system is distinctive and consistently applied: black, lime, and paper; a real logotype; editorial indexing; few stock-UI patterns. It does not look like a generic SaaS template or a cheap theme. Reduced motion is respected in the scripts. Mobile layout is implemented with breakpoints. This audit did not click through a browser.

Strategic perception problems:

- **It feels like a design studio’s reel.** The homepage is a fourteen-chapter scroll film: animated geometry, a drawing logo, a person in a tailored jacket with a lime telephone, a moodboard captioned “Think / Design,” a motion-blurred figure carrying the slogan. That imagery is fashion and identity, not engineering.
- **Premium, and slightly theatrical.** The craft reads as expensive. The length and the chapter counter read as a portfolio piece. A business owner who needs a system repaired may not feel this site is for them. An agency owner may read “creative shop.”
- **AI/technology feel is decorative.** Lines, nodes, and branch graphics illustrate “system” without showing a system. They do not add engineering credibility.
- **Animation is a positioning choice, not a detail.** The hero withholds the offer in favor of the mark. That is the opposite of a studio that wants to be understood in five seconds.
- **Hierarchy fights the sale.** Philosophy, principle, and governance are given full-bleed chapters. The work and the form are late.
- **The header CTA is the one commercially clear visual element.** Keep that pattern.
- **Inner pages share one system.** About, Services, Work, Technologies, and Industries feel like one publication. That consistency is worth keeping. The publication currently has the wrong subject.

Not a problem: color, type scale, or component spacing as such. The problem is that the visual subject is brand mythology and editorial lifestyle, while the position requires engineering credibility and commercial clarity.

---

## Trust & Credibility

### Present

| Signal | What exists |
|--------|-------------|
| Real clients | Six named projects, four with public URLs |
| Client names | CUDDS, Nabila Hayel, ATIIQ, IRON GRIP, Reehan Bahaa, AfterTale |
| Logos | Files exist and are used |
| Case studies | On-page summaries and task lists, not studies |
| Technical evidence | A public stack list; this site’s own ASP.NET implementation; Nabila hosting and server tasks |
| Contact | Phone `+20 1007200870`, email `eterna.eg.ofc@gmail.com` |
| Social | Handle `@eterna.tec` with an empty URL, so it is not a link |
| Status honesty | Iron Grip and AfterTale marked “In development” |
| Restraint | No fabricated metrics |

### Missing

- Testimonials
- Measurable outcomes
- Years in practice, team, or founder
- Location or market (Egypt is only implied by the phone)
- A domain email
- A working social profile URL
- GitHub or other technical proof tied to client work
- Certifications (none are claimed; none should be invented)
- Screenshots or descriptions of the systems themselves
- A published privacy policy
- Any agency or partner reference
- Any production AI or automation evidence

The Gmail address and the unlinked Instagram-style handle are the details that make a careful buyer think freelancer, after the rest of the site has tried to feel like an institution.

---

## Conversion Audit

Scored as an Egyptian business owner or agency owner, 0 impossible through 5 excellent.

### Scenario A — “I need a website / Shopify / technical fix.”

**Score: 2.**

The Work page would eventually reassure them. CUDDS is a repair and rebuild. Nabila is migration and ongoing care. The contact form has “Website.”

The homepage would not. It leads with legacies and AI. Shopify and WordPress never appear, so a buyer using those words cannot confirm fit. “Technical fix” is not a phrase on the site, though the CUDDS tasks describe one.

### Scenario B — “I need software development.”

**Score: 2.**

Services list web applications, APIs, and cloud. That is enough to know Eterna claims software, not only posters.

It is not enough to know what Eterna actually builds. There is no business application, internal tool, or API project. “Software that holds the whole system together” does not describe a deliverable.

### Scenario C — “I want automation.”

**Score: 1.**

“Automation” is a form option and “workflow automation” is a bullet. There is no example of a process, a tool being connected, or a task being removed from a person. The visitor cannot tell whether Eterna automates a shop, a back office, or an AI agent demo.

### Scenario D — “I am a digital agency and need an external developer.”

**Score: 1.**

Nothing invites that relationship. The site presents Eterna as the brand a client hires directly. Technologies would interest an agency’s technical director, and the .NET stack is specific, but the surrounding manifesto and fashion portfolio do not say “reliable engineering capacity.”

### Scenario E — “I want AI automation.”

**Score: 1.**

The site is eager. It is not credible enough to trust with that work. A curious buyer might still write, because the brand looks expensive and the form has “AI Agent” and “Automation.” A skeptical buyer will open Work, see six website stories, and discount the AI chapters. Credibility for a serious AI conversation is weak.

---

## Technical Readiness

Inspected from configuration, startup, pages, and `ProductionReadinessTests`. The suite was not executed in this audit. Recent build outputs exist in the working tree; that is not a clean production certification.

| Check | Finding |
|-------|---------|
| Build | The project is a buildable ASP.NET Core Razor site (`Eterna.Web` and related projects). Tests cover titles, single `h1`, service anchors, 404 sanitization, security headers, sitemap, robots, and health. |
| Broken routes | Unknown marketing routes return a sanitized 404. Service and project “detail” URLs do not exist; links use anchors. |
| Runtime | Startup logs and continues if database initialization fails. Homepage work then falls back to the static catalog. Contact persistence returns an error to the user if the database write fails. |
| Assets | Brand marks, client logos, and three editorial images referenced by the pages are on disk. Favicon is `/images/brand/mark-lime-no-r.png`. |
| Metadata | Each primary page sets its own title and description. Open Graph and Twitter tags are emitted. JSON-LD organization and website nodes use the company name and slogan. |
| Canonical | `Site:CanonicalBaseUrl` is empty. Canonical and `og:url` are omitted until it is set. JSON-LD omits URLs in that case. Sitemap and robots fall back to the request host, which will be wrong if the public host differs. |
| Placeholder content | Privacy is an explicit placeholder, footer-linked, and says “Internal placeholder.” Design system is an internal page on a public URL with `noindex`. |
| Dead links | Social URL is empty by configuration, so the handle is text. Client links that exist use real URLs. CUDDS is `http://`, not `https://`. |
| Contact form | Posts to `/contact`, validates with FluentValidation, honeypot field, rate limit, stores a submission, then sends mail through Resend. `Resend:ApiKey` is empty, so notification fails and the visitor sees “Your project details could not be completed,” even though the row may already be stored. `Contact:IpHashSecret` is empty, so addresses are not hashed. Visitor confirmation is enabled and will also fail without the key. |
| Environment | Production settings file only overrides log levels. Secrets, canonical host, and email are not production-ready in the committed configuration. |
| robots.txt | Allows all crawling and points at a sitemap. Fine for a launch that should be indexed. Wrong host if canonical URL is unset. |
| Sitemap | Includes the seven marketing URLs. Excludes privacy and design system. |
| Open Graph | Present. Image path is the lime wordmark on dark. Absolute image URL depends on the canonical host. |
| Favicon | Present. |
| Analytics | None found. |
| Error pages | 404 and 500 exist, are plain, and do not leak exceptions. They look unfinished next to the rest of the site. They are usable. |
| Mobile | Viewport is set. Styles include layouts under 768px. Not verified in a device browser in this audit. |
| Privacy and the form | The form collects name, email, phone, company, budget, and message. The privacy page says the policy will be published later. A source comment says reviewed privacy language is required before production contact collection. |

---

## Page Readiness

| Page | Classification | Why |
|------|----------------|-----|
| `/` | NEEDS POSITIONING CHANGE | Wrong slogan, wrong audience, AI and enterprise claims ahead of proof, industries that the work does not support, commercial action buried under a brand film. |
| `/about` | NEEDS POSITIONING CHANGE | Defines a solutions company for enterprises, then a vision, mission, values, and logo essay. A buyer still does not learn who runs Eterna or who it is for. |
| `/services` | NEEDS POSITIONING CHANGE | Right three-part skeleton, wrong contents: capability catalog, unproven AI practice, missing integrations and the actual commercial offers. |
| `/work` | NEEDS POSITIONING CHANGE | Facts are usable. The intro sells digital products and AI. The stories are website tasks without a business result. |
| `/technologies` | NOT NEEDED | As a primary public page it adds breadth and unproven AI nouns. Engineering credibility does not require this URL at launch. |
| `/industries` | NOT NEEDED | Duplicates Work and stretches Eterna across sectors and aesthetics. |
| `/contact` | BLOCKED | The page is structurally ready and the service list is strategically wrong. Public use is blocked by the placeholder privacy policy and unconfigured email. |
| `/privacy` | BLOCKED | Placeholder copy on a URL the footer advertises. |
| `/design-system` | NOT NEEDED | Internal reference. Already noindex and unlinked. |
| `/Error`, `/StatusCode` | READY | Functional and safe. Visual finish can wait. |
| `/robots.txt`, `/sitemap.xml` | READY | Behavior is correct once the public host is configured and the sitemap matches the final IA. |

---

## Top 10 Problems

1. **P0 — The site introduces a different company.** “Building Intelligent Legacies” and “software and AI solutions company for modern enterprises” are not the studio, the slogan, or the customer that were finalized.
2. **P0 — Proof contradicts the AI identity.** Agents, RAG, tuned models, and AI Ops are sold as current practice. The only public work is websites.
3. **P0 — The first screen does not say what Eterna does for whom.** A visitor cannot tell, in five seconds, that this is an engineering studio for growing businesses and agencies.
4. **P0 — Agencies are invisible.** One of the two primary audiences is not mentioned.
5. **P0 — The homepage claims markets and capabilities the portfolio does not contain.** Real estate, healthcare, professional services, mobile applications, machine learning, domain-tuned LLMs.
6. **P0 — Contact is not publicly safe to turn on.** Privacy is a placeholder, and Resend is not configured, so an inquiry is stored and then reported as failed.
7. **P1 — Services are a capability catalog, not an offer.** Integrations, automation, Shopify, and WordPress are either missing or reduced to jargon. A buyer cannot purchase a clear engagement.
8. **P1 — Work proves taste and website labor, not business outcomes.** No problem, no result, no stack per project. The set is also aesthetically fashion and home, which pulls the brand toward a design portfolio.
9. **P1 — Primary navigation is too wide.** Technologies and Industries teach range. They delay the path from understanding to proof to contact.
10. **P1 — The visual film behaves like a creative-agency reel.** Editorial lifestyle photography, a fourteen-chapter counter, and a hero that animates the logo instead of stating the offer make Eterna look like a brand studio. The Gmail address then makes it look small.

---

## Top 10 Strengths

1. **The three-practice skeleton already exists** and can be renamed toward Software Systems, Intelligent Integration, and AI Workflows without inventing a new site.
2. **Client work is real and named,** with live links and no invented metrics.
3. **CUDDS and Nabila Hayel already match “improve and keep a system running.”** That is the most credible story the site owns.
4. **Unfinished work is labeled** “In development” instead of presented as a completed case.
5. **The contact path is consistent:** header button, real form, validation, honeypot, rate limit, and a dedicated page.
6. **The visual system is coherent and does not look like a generic SaaS template.** It can survive a change of message.
7. **Inner pages share one editorial structure,** so a copy pass will not require six unrelated redesigns.
8. **The stack is specific** where it is honest: C#, ASP.NET Core, SQL, Docker, GitHub Actions. Specific beats “cutting-edge.”
9. **The Work page already lists how an engagement can start:** repair, rebuild, redesign, migrate, manage, develop. That is closer to the promise than the homepage manifesto.
10. **Technical hygiene is real:** unique titles, sanitized errors, security headers, sitemap split from private URLs, reduced-motion handling. Launch failure is strategic and operational, not a broken front end.

---

## Keep / Change / Remove

### KEEP

- The name, the mark, and a single header action: “Start a project.”
- A three-part services structure, as structure.
- Named clients, logos, live links, and the “in development” label.
- CUDDS and Nabila as the lead proof of improving an existing system.
- The Work entry points: troubleshoot, rebuild, redesign, migrate, manage, develop.
- One inquiry form with the current serious fields.
- Restraint: do not add testimonials, years, or results that are not real.
- The shared page system and the non-generic visual craft.
- Error, status, health, robots, and sitemap mechanisms.
- Human oversight as a principle, once AI is no longer the unproven hero.

### CHANGE

- Slogan, title, meta description, footer statement, and About definition to the studio position. Do not leave “Legacies” and “modern enterprises” in place.
- Hero so the first screen states the category, the customer, and the promise, with the project CTA.
- Pillar language: drop “enterprise”; describe systems, integration, and workflows in operational words; put weight on the work that exists.
- Services so each public item is something a business or agency can hire, with integrations and automation stated plainly.
- Work introductions so they stop claiming AI and “emerging digital experiences,” and so the best projects state the problem and the outcome that can actually be said.
- Contact service list so it matches that offer.
- About so it says who Eterna is, who it works with, and how it engages. Vision, values, and the logo essay should shrink.
- Homepage order so proof and the offer precede philosophy.
- Navigation so Technologies and Industries are not peers of Services and Work.
- Public contact identity when a domain mailbox and a real social URL exist.
- Canonical host, mail configuration, and privacy copy before the form is public.

### REMOVE

- Homepage industries that have no work: real estate, healthcare, professional services.
- Homepage chapters that sell a philosophy before an offer: the opening manifesto, the editorial “human” chapter, “Why Eterna,” the governance chapter, and the slogan lockup as the close.
- Public claims with no engagement behind them: domain-tuned LLMs, micro-agent pipelines, machine learning models as a service, AI Ops, “smart features,” and mobile as a lead offer.
- “AI” from the Work page’s focus list until a project supports it.
- Technologies and Industries from primary navigation.
- The visible “Internal placeholder” privacy state. The URL should remain; the placeholder must not ship.

---

## Missing Elements

Required for the new position, and not on the site now:

- The category line: software and AI engineering studio.
- The customer: growing businesses, and agencies that need engineering capacity.
- The promise in commercial language: build, improve, and automate the systems behind the business.
- Integrations as a recognizable offer.
- Automation described as operational work, not as an AI feature list.
- A clear split between what is done now (software, sites, commerce, integrations, care of existing systems) and what is the direction (AI workflows and agents), so the direction does not impersonate a track record.
- Shopify and WordPress, only if they are real current delivery. They are absent. They should not be added merely to match a strategy list.
- One proof story with problem, intervention, and outcome.
- A sentence that tells an agency it can hire Eterna as engineering capacity.
- A published privacy notice suitable for the form.
- A production mailbox and a configured notification path.
- A canonical production URL in configuration.

Not required for the position, and not recommended as new pages: an industries directory, a technologies encyclopedia, a governance white paper, a logo story, separate pages per unproven AI technique.

---

## Recommended Homepage Structure

Copy is not written here. Order only.

1. **Hero**
   - Objective: identify the studio in one screen.
   - Key message: software and AI engineering studio; build, improve, and automate systems for growing businesses.
   - Proof needed: none in the hero. Do not spend the screen on the logo film.
   - CTA: Start a project.

2. **Who it is for**
   - Objective: stop the enterprise and design-agency misread.
   - Key message: growing businesses, and agencies that need reliable engineering.
   - Proof needed: none beyond clarity. Do not invent agency logos.
   - CTA: none, or a text link to services.

3. **Three pillars**
   - Objective: make the offer scannable.
   - Key message: Software Systems; Intelligent Integration; AI Workflows. The third is the direction, described more quietly than the first.
   - Proof needed: one concrete phrase per pillar tied to real work where it exists, and plain language where it does not.
   - CTA: links into the services page anchors.

4. **What can be hired now**
   - Objective: translate pillars into current commercial work.
   - Key message: custom software, website and commerce engineering, integrations, automation. Name Shopify or WordPress only when accurate.
   - Proof needed: the matching projects, not a longer adjective list.
   - CTA: Start a project, with the relevant service able to be chosen.

5. **Selected work**
   - Objective: prove the first pillar and the “improve” promise.
   - Key message: existing systems repaired, rebuilt, migrated, and looked after. Lead with CUDDS and Nabila.
   - Proof needed: the live sites already linked. Add a result only if it is true.
   - CTA: All work.

6. **How an engagement starts**
   - Objective: show Eterna can enter an existing mess, not only a blank brief.
   - Key message: the current Work entry points — repair, rebuild, migrate, build, ongoing care.
   - Proof needed: those modes already match the projects.
   - CTA: none.

7. **Inquiry**
   - Objective: convert without a second slogan film.
   - Key message: send the context of the system.
   - Proof needed: a real privacy notice and a mailbox that receives the form.
   - CTA: submit the form.

Do not put philosophy, governance, a technology museum, or an industry cloud on this page.

---

## Recommended Public IA

```
/                 Home
/services         Services (three pillars and the current offers)
/work             Work (the projects, grouped by the kind of problem if useful)
/about            About (short: who, who we work with, how we work)
/contact          Contact
/privacy          Privacy (footer only)
```

Not in the header:

- Technologies. A short stack can live on Services. A full page can return later if a technical buyer needs it.
- Industries. Markets can be a line on each project.
- Design system. Stay unlinked.
- Individual project or service URLs. Do not create them to make the site look larger. Anchors are enough until a project has a real story worth a page.

Agency fit should be a clear passage on Home, Services, and About, not a separate vanity page, until there is a partnership to show.

---

## Launch Blockers

Only what should stop a public launch:

1. The public definition still says “Intelligent Legacies,” “solutions company,” and “modern enterprises.”
2. AI, agent, model, and enterprise claims are presented as current practice without work behind them.
3. Homepage markets include industries with no projects.
4. Agencies, a primary audience, are unaddressed, so half the position is missing at launch.
5. `/privacy` is a placeholder while the form collects personal data.
6. Contact email is not configured (`Resend:ApiKey` empty). The visitor is told the inquiry failed.
7. `Site:CanonicalBaseUrl` is empty, so canonical URLs, absolute social metadata, and a stable sitemap host are not set.

---

## Post-Launch Improvements

Do not wait on these to open the site, once the blockers above are done:

- Deeper project stories with outcomes and screenshots, when the facts exist.
- Per-project technologies.
- A quieter technologies note for technical buyers.
- Analytics.
- A domain email and a real social link, if the Gmail and unlinked handle are temporary but the rest of the position is honest.
- Founder or studio facts, when there is something true to say. Absence is better than a fabricated team.
- Visual simplification of the homepage film after the message is fixed. The message is the blocker; the reel is the next design pass.
- Error-page visual alignment with the rest of the site.
- Case-level pages, only after a project can carry a business narrative.
- Public AI workflow examples, only after a real engagement exists.
- Agency proof, only after an agency engagement can be named or described honestly.

---

## Recommended Next Step

Rewrite the existing public copy and navigation in place so the site states the finalized studio position and deletes every claim the current work cannot support.

Do not add pages. Do not restyle the system. Do not start with SEO.

The first editing surface is the homepage hero, the three practices, About’s opening definition, the Work introduction, the contact service list, and removal of Technologies and Industries from the primary nav.

---

| Area | Current State | Target State | Priority |
|------|---------------|--------------|----------|
| Category | Software and AI solutions company | Software and AI engineering studio | P0 |
| Slogan | Building Intelligent Legacies | The finalized studio line, applied consistently | P0 |
| Audience | Modern enterprises; fashion and commerce implied by the work | Growing businesses and agencies needing engineering capacity | P0 |
| Hero | Logo film and a poetic headline | Offer, customer, and project CTA in the first screen | P0 |
| Pillars | Three practices, enterprise and agent-heavy | Software Systems, Intelligent Integration, AI Workflows, weighted to the evidence | P0 |
| AI claims | Equal to the identity, unproven | Supporting direction, no unearned techniques | P0 |
| Services | Capability catalog, mobile and ML included | Hireable current work, plus a quieter AI direction | P1 |
| Integrations and automation | Absent or reduced to bullets | Plain offers under the pillars | P1 |
| Shopify / WordPress | Absent | Named only if they are real current work | P1 |
| Portfolio | Website tasks, no outcomes, AI mentioned in the intro | Problem and intervention stories; no AI label without an AI project | P1 |
| Industries | Primary page, plus a homepage list that overclaims | Folded into Work; unsupported markets removed | P1 |
| Technologies | Primary page and a homepage chapter | Short stack note; not primary nav | P2 |
| Agencies | Not mentioned | Stated on Home, Services, and About | P0 |
| About | Manifesto, values, logo essay | Short studio explanation | P1 |
| Trust | Real clients; Gmail; no results; placeholder privacy | Same clients, honest limits, working contact identity, real privacy notice | P0 |
| Contact | Real form; email not configured | Form that arrives, with a matching service list | P0 |
| Navigation | Six primary items | Home, Services, Work, About, Contact | P1 |
| Visual narrative | Fourteen-chapter editorial film | Same craft, commercial hierarchy | P2 |
| Canonical host and indexing | Mechanisms exist; host unset | Production host set; sitemap matches the IA | P0 |
