"""Synthetic, AI-authored fixtures, written before running either model.

Not private user notes or an independently human-labelled retrieval benchmark.
Query families are split together. Distractors intentionally share topics.
"""
import json
from pathlib import Path

# title | body | meaning query | literal query
FAMILIES = """
Recruiter call checklist|Charge the headset, test the microphone, review the job description and prepare two questions about the team.|things to prepare before an interview|Recruiter call checklist
Cabin bag essentials|Pack the passport, boarding pass, charger and prescription medicine in the small bag that goes on the plane.|what should stay with me during a flight|boarding pass
Weekly meal prep|Cook a pot of lentils, roast vegetables and divide the portions into five lunch containers on Sunday.|making weekday lunches ahead of time|five lunch containers
Moving day reminders|Photograph the utility meters, return the keys and tell the bank the new mailing address before leaving the flat.|tasks when leaving my old apartment|utility meters
Database coursework|Compare a full table scan with a B-tree index. Record execution plans before and after adding an index on customer_id.|how to make slow record lookups faster|customer_id
Rainy commute|Leave waterproof shoes and a compact umbrella in the office drawer. Keep a dry pair of socks there too.|getting to work without soaking my feet|waterproof shoes
Quiet study routine|Put the phone in another room, work for twenty-five minutes, then take a five-minute break.|how to concentrate without distractions|twenty-five minutes
Annual eye appointment|Bring the current glasses and a list of changes in vision. Ask whether the prescription needs updating.|preparing to have my eyesight checked|Annual eye appointment
Router reset|Hold the rear reset button for ten seconds only after saving the Wi-Fi configuration. Re-enter the ISP credentials afterward.|recovering the home internet box settings|ISP credentials
Presentation rehearsal|Run through the slides out loud, time each section and practise the opening without reading the screen.|getting ready to speak in front of people|Presentation rehearsal
Bike puncture kit|Carry tyre levers, a spare tube and a miniature pump. Check the wheel for glass before inserting the replacement.|repairing a flat wheel while cycling|tyre levers
Gift for Maya|Maya likes ceramic mugs and mint tea. Avoid scented candles because the fragrance gives her headaches.|a birthday present that will not trigger her migraines|ceramic mugs
Passport renewal|Bring the old travel document, two recent photos and the appointment confirmation to the immigration office.|replacing an expiring document for international trips|immigration office
Desk ergonomics|Raise the display to eye level, support the lower back and keep both feet flat on the floor.|stopping neck pain while working at a computer|lower back
Emergency fund|Keep three months of essential expenses in a separate savings account before making speculative investments.|money set aside if I unexpectedly lose my job|essential expenses
Dry plant rescue|Check soil moisture with a finger before adding water. Yellow leaves may mean overwatering rather than thirst.|why my houseplant leaves are turning yellow|overwatering
Cold brew recipe|Mix coarse coffee grounds with cold water. Refrigerate overnight and strain through a paper filter in the morning.|making iced caffeine without boiling anything|coarse coffee grounds
Hotel arrival|Booking reference HJ-48291. Reception closes at 10 pm; call ahead for the key safe code if the train is delayed.|getting into my accommodation late at night|HJ-48291
Model evaluation|Split the data before fitting preprocessing. Compare validation metrics and reserve the test set for the final result.|avoiding information leakage when assessing machine learning|Split the data
Phone backup|Copy photos to the laptop and export contacts before restoring factory settings. Verify a few files open correctly.|saving my pictures before wiping a handset|export contacts
Vet visit|Write down when Milo stopped eating and take a stool sample. Mention the new brand of food.|what to bring when my pet is unwell|Milo
Rental deposit|Take dated pictures of every room and keep the signed inventory. Email damage reports before moving furniture in.|protecting myself from unfair landlord deductions|signed inventory
Running recovery|After a hard session, do an easy walk, drink water and sleep early. Do not repeat intervals the next morning.|recovering after intense exercise|repeat intervals
Scholarship submission|Application ID EDU-7316. Upload the transcript and ask the referee to send a recommendation before Friday.|documents needed to apply for study funding|EDU-7316
Bread proofing|Let the dough rise until doubled. If the kitchen is cold, move the bowl near a warm switched-off oven.|helping yeast dough expand in a chilly room|Bread proofing
Lost bank card|Freeze the card in the banking app, review recent transactions and request a replacement. Never share the PIN.|what to do when my wallet goes missing|Never share the PIN
Git recovery|Use git reflog to find the earlier commit, then create a rescue branch before attempting any reset.|finding work after accidentally changing repository history|git reflog
Laundry symbols|Wash wool on a cool gentle cycle and lay it flat to dry. Hot water and a tumble dryer can shrink it.|keeping a sweater from becoming too small|Wash wool
Family reunion|Ask each household for dietary restrictions and headcount. Reserve two large tables near the entrance for grandparents.|organising a meal for relatives with different food needs|dietary restrictions
Smoke alarm check|Press the test button monthly and replace a weak battery. Do not disconnect the detector while cooking.|checking that the house fire warning works|Smoke alarm check
Freelance invoice|Send invoice INV-2026-118 to accounts@northstar.example. Payment is due thirty days after receipt.|where to send my bill for contract work|INV-2026-118
Train connection|There are only eight minutes to change platforms at Central. Sit near the exit and check the departure board immediately.|avoiding missing the next service during a short transfer|eight minutes
Food allergy reminder|Sam cannot eat peanuts. Check sauces and shared cooking utensils, not just the ingredient list on the main dish.|preventing cross contamination when cooking for Sam|Sam cannot eat peanuts
Exam revision|Practise recalling answers without the textbook, then revisit difficult topics after one, three and seven days.|remembering course material for longer|one, three and seven days
Laptop overheating|Clear dust from the vents and use the computer on a hard surface. Do not cover the fan intake with bedding.|why the notebook computer gets hot on my bed|fan intake
Swimming lesson|Bring goggles, a towel and a padlock for the changing-room locker. Arrive early to get used to the pool.|what to pack for learning to move in water|changing-room locker
Tax folder|Collect payslips, charity receipts and deductible work expenses in the annual folder before filing the return.|paperwork for reporting my income|charity receipts
Kitchen knife care|Wash by hand, dry promptly and store in a sheath. Hone the edge regularly; avoid the dishwasher.|keeping cooking blades sharp and free of rust|Hone the edge
Conference networking|Prepare a short introduction and follow up with people the next day. Mention something specific from the conversation.|making professional connections at an event|short introduction
Car service|The engine oil and filter are due at 60000 km. Ask the mechanic to inspect the brake pads and tyre wear.|maintenance needed before a long road trip|60000 km
Apartment viewing|Check water pressure, mobile reception, window seals and noise from the street before signing a lease.|things to inspect before renting a place|window seals
Dog sitter instructions|Give Pepper one scoop at 7 am and another at 6 pm. Keep the garden gate latched; she chases bicycles.|how someone should look after my dog while I am away|Pepper
Password manager migration|Export the vault only on a trusted computer, import into the new manager and delete the unencrypted export afterward.|moving stored credentials without leaving an exposed copy|unencrypted export
Freezer inventory|Label each container with the date and use older portions first. Move tomorrow's dinner into the refrigerator tonight.|thawing a prepared meal safely for the next day|older portions first
Flight anxiety|Download calming music, practise slow breathing and tell the cabin crew if panic starts. Avoid extra espresso.|feeling less frightened while travelling by air|Flight anxiety
""".strip().splitlines()

NEGATIVES = [
    "launch trajectory for a reusable rocket", "medieval Scandinavian royal succession", "underwater welding certification fees",
    "synthesising a new antibiotic molecule", "rules for Olympic pole vault scoring", "translating an ancient Sanskrit poem",
    "the mating dance of a bird of paradise", "choosing uranium isotopes for a reactor", "how to cast a bronze sculpture",
    "submarine sonar calibration procedure", "the orbital period of Neptune", "historical population of the Aztec empire",
    "professional curling stone specifications", "the proof of Fermat's last theorem", "deep sea coral reproductive biology",
    "how to weave a Persian rug", "Belgian constitutional law precedents", "a catalogue of extinct marsupials",
    "operating an industrial glass furnace", "licensing a commercial fishing trawler", "the geology of Martian volcanoes",
    "medieval lute tuning notation", "the chemistry of photographic darkroom fixer", "designing a suspension bridge cable",
    "a biography of an eighteenth century admiral", "aerodynamics of supersonic fighter jets", "harvesting latex from rubber trees",
    "snow leopard migration routes", "equations for quantum entanglement", "the history of Byzantine mosaics",
]


def build():
    notes, queries = [], []
    for i, line in enumerate(FAMILIES):
        title, body, meaning, literal = line.split("|")
        note_id = f"n{i:03}"
        split = "dev" if i % 3 == 0 else "test"
        notes.append({"id": note_id, "text": title + "\n" + body})
        for category, query in [("meaning", meaning), ("literal", literal)]:
            queries.append({"id": f"q{i:03}-{category}", "split": split, "category": category,
                            "query": query, "relevant": [note_id]})
        # Similar topic titles, but administrative details rather than the target instructions.
        for kind, text in [
            ("receipt", f"Receipt filed for {title.lower()}. The expense was reimbursed last month. Keep the scanned receipt until the annual review."),
            ("calendar", f"Previous discussion about {title.lower()} took place on Tuesday at noon. The next meeting time has not been agreed."),
            ("archive", f"Old draft about {title.lower()} was withdrawn. The outline is incomplete and contains no current instructions. Ask the organiser for the replacement.")]:
            notes.append({"id": f"d{i:03}-{kind}", "text": f"{title} — {kind}\n{text}"})
    for i, query in enumerate(NEGATIVES):
        queries.append({"id": f"negative-{i:02}", "split": "dev" if i < 10 else "test",
                        "category": "no-answer", "query": query, "relevant": []})
    for i in range(20):
        notes.append({"id": f"misc-{i:02}", "text": f"Stationery shelf {i+1}\nKeep the spare envelopes, blue pens and blank folders in tray {i+1}. Inventory checked in September."})
    assert len(notes) == 200 and len(queries) == 120
    return {"label": "Synthetic AI-authored English retrieval fixture; not independently human reviewed",
            "notes": notes, "queries": queries}


if __name__ == "__main__":
    path = Path(__file__).with_name("dataset.json")
    path.write_text(json.dumps(build(), indent=2, ensure_ascii=False), encoding="utf-8")
    print(path)
