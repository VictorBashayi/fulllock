package com.f1controller.engineer

import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

private fun ask(topic: Topic, target: Target = Target.NONE) = Heard.Ask(topic, target)
private val gapAhead = ask(Topic.GAP, Target.AHEAD)
private val gapBehind = ask(Topic.GAP, Target.BEHIND)
private val catchAhead = ask(Topic.CATCHING, Target.AHEAD)
private val catchBehind = ask(Topic.CATCHING, Target.BEHIND)

private val cases: List<Pair<Heard, List<String>>> = listOf(
    gapAhead to listOf(
        "how far behind the guy are we", "how far behind that car are we", "how far behind him are we", "how close are we behind him", "how close behind him am i", "ok how far behind are we", "okay how close are we to the car ahead", "are we far behind", "are we close to the car ahead", "do we have anyone close ahead", "have we got a gap ahead", "are we ok ahead", "how close am i to the car in front", "and how far ahead is he", "what's the latest on the gap", "gap to the red car", "how far am i from the front", "how far am i from front", "how far back am i from him", "am i behind him", "am i behind",
        "get back to me with the gap", "can we get the gap", "can you give us the gap",
        "how far behind are we", "how far behind we", "gap front", "how far is the guy front", "how far back am i", "tell me how far behind i am", "gap ahead and what's my position", "gap ahead and how are my tyres",
        "what's the gap to the car ahead", "how far is the guy in front", "gap", "what's the gap",
        "how far behind am i", "how far is he ahead of me", "how close is the car in front", "[unk] gap [unk] ahead",
        "can i have the gap ahead", "am i close to the car ahead", "how far am i from the guy in front", "and in front",
        "how far am i behind him",
    ),
    gapBehind to listOf(
        "are we ok behind", "are we good behind", "am i ok behind", "am i good behind", "are we safe behind", "am i safe behind", "do we have anyone close behind", "do i have anyone close behind me", "have we got anyone close behind", "have i got anybody behind", "is anyone close behind", "is there anyone behind us", "how close is he behind me", "how close is the car behind us", "how much have we got behind", "how far back is the car behind", "how far ahead of him are we", "how far are we ahead", "latest on the gap behind", "do i have any one behind me", "have i got any one behind", "what have i got behind", "i want to know how far behind he is",
        "how far ahead are we", "how far back is he", "gap back", "how close am i to the one behind", "am i clear behind", "are we clear behind", "gap behind and how are my tyres", "gap behind and when should i pit",
        "gap behind", "who's close behind me how far", "how far ahead am i", "what's the gap to the guy behind",
        "is it quiet behind",
    ),
    catchAhead to listOf(
        "are we losing time to the car ahead", "will we catch him", "can we catch him", "are we closing in on him", "are we gaining on him", "have we caught him", "am i losing to the car ahead", "am i losing him",
        "have i caught him", "have we caught them", "are we catching them", "am i losing time to the car ahead", "are we losing time to him", "are they pulling away", "am i getting closer", "have i caught up",
        "am i catching him", "am i gaining on the car ahead", "is he pulling away", "tell me if i'm catching him",
        "am i closing",
    ),
    catchBehind to listOf(
        "are we going to get caught", "will we get caught", "are we about to get caught", "am i going to get caught", "are we getting caught", "am i getting caught by him", "is he going to catch us", "will they catch us", "is the blue car catching me", "is the red car catching us", "are we being caught", "am i being caught", "are we pulling away", "are they catching us", "they're catching us", "have they caught us", "getting caught", "is he gaining time on me", "is he getting closer",
        "is he catching me", "am i pulling away", "is the car behind closing", "is he gaining on me",
        "am i getting caught",
    ),
    ask(Topic.POSITION) to listOf(
        "am i in the lead", "are we in the lead",
        "where are we", "where are we now", "am i leading", "are we still leading the race","what position am i in", "where am i", "what place are we"),
    ask(Topic.LAPS_LEFT) to listOf(
        "is this our last lap", "are we on our last lap", "is this my last lap", "am i on my last lap", "are we last lap", "am i on last lap", "is this last lap", "we're on our last lap", "is it the last lap", "we're on the last lap",
        "how far to the end", "how close are we to the end", "how long to the end", "how far to the finish", "are we on the last lap", "am i on the last lap", "we on the last lap", "how many laps to the finish", "what lap is this", "what lap am i on",
        "how many laps left", "how many laps to go", "is this the last lap", "what lap are we on", "how long to go",
        "is it the final lap", "what lap is it",
    ),
    ask(Topic.TYRES) to listOf(
        "how much tyre have i got left", "how much tyre left",
        "how are my tyres", "how are my tires", "how are the tyres holding up", "copy that how are my tyres",
        "do i need to save my tyres", 
    ),
    ask(Topic.TYRE_TEMPS) to listOf("tyre temperatures", "what are my tire temps", "are the tyres too hot"),
    ask(Topic.TYRE_AGE) to listOf(
        "how long have we been on these tyres", "how long have i been on these", "how many laps have these tyres done", "laps done on these tyres","how old are these tyres", "what's the tyre age", "how many laps on these tyres"),
    ask(Topic.LAST_LAP) to listOf(
        "what was our last lap", "how was our last lap", "how was my last lap time", "what is my last lap time", "what was my last lap", "last lap time", "how was that lap", "what is my last lap",
        "how did that lap go", "what did i do on the last lap"),
    ask(Topic.BEST_LAP) to listOf(
        "what's my fastest lap", "our fastest lap","my best lap", "what's my best time"),
    ask(Topic.SECTOR_LOSS) to listOf(
        "how much are we losing", "how much time am i losing", "where are we losing time", "where are we losing time","where am i losing time", "how was that sector", "which sector am i losing in"),
    ask(Topic.FUEL) to listOf(
        "do i have enough fuel to finish", "can we finish on this fuel", "enough fuel to the end",
        "do i need to save fuel", "am i behind on fuel", "how's the fuel", "do i need to lift and coast",
    ),
    ask(Topic.BATTERY) to listOf(
        "how much energy", "how's the ers","how much battery", "how's the battery looking"),
    ask(Topic.FLAGS) to listOf(
        "is the virtual out", "is the red flag out", "is it still yellow", "is there a yellow in sector two", "is it yellow", "is it red", "blue in sector one", "yellow sector two", "virtual safety car","is the safety car out", "is there a yellow flag", "is it a virtual safety car"),
    ask(Topic.RAIN) to listOf(
        "has it stopped raining", "when does the rain come in", "stopped raining","is it going to rain", "when is the rain coming", "what's the weather doing"),
    ask(Topic.DAMAGE) to listOf(
        "is my front left damaged", "is the rear right broken","any damage", "is my front wing broken", "how's the floor"),
    ask(Topic.SUMMARY) to listOf(
        "what's the latest", "what the latest mate","how are we doing", "how am i doing mate", "give me an update", "how's it going"),
    Heard.SayAgain to listOf(
        "i didn't catch that", "did not catch that", "didn't catch that", "sorry i didn't hear that", "what was that", "sorry what was that","say again", "can you say that again", "repeat that", "come again", "what did you say"),
    Heard.Copy to listOf(
        "ok", "okay","copy that", "copy", "roger", "ok got it", "understood mate"),
    Heard.Quiet to listOf(
        "don't talk for the last few laps", "leave me alone for the last lap", "shut up for the last lap", "quiet on the last lap", "stay quiet", "stop talking until the last lap",
        "i can't talk right now", "can't talk", "i can not talk now", "quiet for the last few laps", "quiet for a few laps", "quiet the last laps","quiet please", "leave me alone", "stop talking", "shut up", "don't talk to me", "be quiet",
        "keep quiet for a bit", "you talk too much"),
    Heard.Talk to listOf(
        "don't stop talking", "please don't stop talking", "keep talking", "you can talk", "you can talk now", "you can speak again"),
    ask(Topic.TYRES, Target.FRONT_LEFT) to listOf("how's the front left tyre", "how's the front left", "how's the front left looking"),
    ask(Topic.TYRES, Target.REAR_RIGHT) to listOf("how's the rear right", "how's he rear right", "how much wear on my rear right"),
    ask(Topic.TYRE_TEMPS, Target.REAR_RIGHT) to listOf(
        "what's my rear right tyre temperature", "what's the temperature of my rear right", "temperature rear right",
        "what's he rear right tyre temperature", "how hot is my rear right tyre", "tyre temperature for my rear right"),
    ask(Topic.TYRE_TEMPS, Target.FRONT_LEFT) to listOf("what's the temperature in my front left"),
    ask(Topic.TYRES) to listOf(
        "how many laps can i do on these tyres", "how many laps will these tyres do", "can i finish on these tyres",
        "how many laps are left in these tyres", "will these tyres last", "can i make it to the end on these"),
    ask(Topic.TYRE_TEMPS) to listOf("what's he tyre temperature"),
    catchAhead to listOf("how much am i gaining on the car ahead", "how much am i gaining to the car ahead",
        "when will i catch him", "am i gaining on he car ahead", "how much am i gaining on him"),
    gapAhead to listOf("what's he gap to the car ahead", "what's he gap"),
    ask(Topic.PIT_WINDOW) to listOf(
        "am i pitting this lap", "are we pitting this lap", "when am i pitting", "when are we pitting", "when should i pit",
        "box this lap", "should i box", "do i box this lap", "what lap are we boxing", "what lap do i pit", "is it box this lap",
        "when is my pit stop", "when is the pit stop", "how many laps until i pit", "what's the latest i can go",
        "what's the latest lap i can pit", "stay out", "should i stay out", "should i pit or stay out", "should i come in",
        "when do i stop", "do i need to stop again", "when is my next stop", "how many stops are we planned for",
        "what's the strategy", "am i boxing this lap", "pit this lap", "when do we box", "is this the lap to pit", "do i pit now",
        "should we box now", "is it time to pit", "am i coming in this lap", "when am i coming in", "what's the plan for the pit stop", "am i pitting for new tyres this lap", "when is he pit stop"),
    ask(Topic.PIT_REJOIN) to listOf(
        "if i pit where will i come out", "where will i come out", "if i pit now where do i come out", "where do we rejoin",
        "what position will i be in if i pit", "how many places will i lose if i pit", "will i come out ahead of him",
        "if i pit under this safety car what do i lose", "how many places do i drop if i box"),
    ask(Topic.CAR_TYRES, Target.AHEAD) to listOf("what tyres is he on", "what tyres is the car ahead on",
        "how old are his tyres", "what tyres is the guy in front on"),
    ask(Topic.CAR_TYRES, Target.BEHIND) to listOf("what tyres is the car behind on", "how old are the tyres on the car behind"),
    ask(Topic.PENALTIES) to listOf("any penalties", "do i have a penalty", "how many warnings do i have", "am i at risk on track limits"),
    ask(Topic.TYRES) to listOf("how are my tyres right now", "how much longer will these tyres last"),
    gapAhead to listOf("what's the gap to the car in front right now"),
    ask(Topic.FUEL) to listOf("can i make it to the finish on fuel"),
    Heard.Quiet to listOf("stop talking please", "no more talking"),
    ask(Topic.PACE) to listOf("is my pace good", "how's my pace"),
    ask(Topic.STOPS, Target.AHEAD) to listOf("is he pitting this lap", "is he in the pits", "has the car ahead pitted", "has he stopped"),
    ask(Topic.PIT_TIME) to listOf("how long was my pit stop"),
    ask(Topic.NEXT_TYRE) to listOf("what tyres are we going on at the pit stop", "should i come in it's raining", "which tyre next",
        "what tyre should i go on", "what's the best tyre"),
    ask(Topic.CAR_PENALTIES, Target.AHEAD) to listOf("does he have a penalty"),
    ask(Topic.CAR_DAMAGE, Target.AHEAD) to listOf("does he have any damage"),
    ask(Topic.CAR_PACE, Target.AHEAD) to listOf("what's his pace", "pace of guy ahead"),
    ask(Topic.CAR_PACE, Target.BEHIND) to listOf("pace of guy behind"),
    ask(Topic.CAR_BATTERY, Target.BEHIND) to listOf("ers of guy behind"),
    ask(Topic.CAR_SECTORS, Target.LEADER) to listOf("which sector am i faster than the leader"),
    ask(Topic.CAR_SECTORS, Target.AHEAD) to listOf("where am i losing time to him"),
    ask(Topic.CAR_REPORT, Target.AHEAD) to listOf("where are they", "how are they doing", "who's ahead", "how is he doing", "update on guy ahead"),
    ask(Topic.CAR_REPORT, Target.LEADER) to listOf("who's in the lead"),
    ask(Topic.CAR_REPORT, Target.TEAMMATE) to listOf("where's my teammate"),
    ask(Topic.GAP, Target.LEADER) to listOf("gap to the leader", "gap to leader", "what's he gap to he leader"),
    ask(Topic.GAP, Target.position(3)) to listOf("what's the gap to p three"),
    ask(Topic.UNDERCUT, Target.AHEAD) to listOf("undercut or stay out"),
    ask(Topic.FASTEST_LAP) to listOf("what's the fastest lap", "who has the fastest lap"),
    ask(Topic.CARS_RUNNING) to listOf("who's out"),
    // Misheard over engine noise
    ask(Topic.POSITION) to listOf("am i in the leader"),
    catchAhead to listOf("tell me if i catching him"),
    ask(Topic.TYRES) to listOf("how are my tyres raikkonen"),
    Heard.Unknown to listOf("did nikita", "is kimi"),
    ask(Topic.CAR_REPORT, Target.driver(7)) to listOf("hamilton", "is hamilton out"),
    ask(Topic.TRACK_TEMP) to listOf("track temperature"),
    ask(Topic.BRAKES) to listOf("what are my brake temperatures"),
    ask(Topic.ENGINE) to listOf("how's the engine"),
    ask(Topic.DRS) to listOf("drs fault"),
    ask(Topic.DELTA) to listOf("safety car delta"),
    ask(Topic.BEST_SECTORS) to listOf("my fastest sector", "my best sector"),
    ask(Topic.PIT_WINDOW) to listOf("when them pits", "next pits next next bit stop"),
    ask(Topic.CAR_TYRES, Target.AHEAD) to listOf("what tires guy had on"),
    ask(Topic.SECTOR_LOSS) to listOf("where my losing time", "where can i fastest", "can i improve"),
    ask(Topic.SECTOR_GAIN) to listOf("where make gaining time", "where did we gain time"),
    Heard.NotYet to listOf(
        "where will i finish", "is he leading", "give me the gap every lap", "stop the gaps", "how heavy is the rain", "no more gaps",
    ),
    Heard.Unknown to listOf(
        "are we ok", "did not get him",
        "i didn't catch him",
        "", "banana", "[unk]", "how are [unk]", "the car", "gap ahead and behind", "why are you so quiet",
        "what are you doing", "you are very quiet", "it's quiet", "what's the gap to the car i'm behind",
    ),
)

class QuestionParserTest {
    /** The PC window's Engineer page (MainWindow.xaml) tells people these work. */
    @Test
    fun everyExampleOnThePcWindowIsUnderstood() {
        for (q in listOf(
            "gap to the car ahead",
            "am i catching him",
            "am i being caught",
            "how are my tyres",
            "how hot is my rear right tyre",
            "do i have enough fuel to finish",
            "am i pitting this lap",
            "has the car ahead pitted",
            "what tyres is the guy ahead on",
            "where am i losing time",
            "where am i gaining time",
            "best lap",
            "what's my position",
            "how many laps left",
            "any penalties",
            "any damage",
            "battery of the car behind",
            "is it going to rain",
        )) assertTrue(q, QuestionParser().parse(q) is Heard.Ask)
    }

    @Test fun sentences() {
        val wrong = cases.flatMap { (want, texts) ->
            texts.mapNotNull { t ->
                val got = QuestionParser().parse(t)
                if (got == want) null else "'$t': want $want, got $got"
            }
        }
        assertTrue(wrong.joinToString("\n"), wrong.isEmpty())
    }

    @Test fun everyDatabaseQuestionIsUnderstood() {
        val wrong = RaceQuestions.phrases.mapNotNull { p ->
            val want = when (p.label) {
                "SAY_AGAIN" -> Heard.SayAgain
                "COPY" -> Heard.Copy
                "QUIET" -> Heard.Quiet
                "TALK" -> Heard.Talk
                else -> Heard.Ask(Topic.valueOf(p.label), p.target)
            }
            val got = QuestionParser().parse(p.text)
            if (got == want) null else "'${p.text}': want $want, got $got"
        }
        assertTrue("${wrong.size} of ${RaceQuestions.phrases.size} wrong\n" + wrong.joinToString("\n"), wrong.isEmpty())
    }

    @Test fun followUpsUseTheLastCar() {
        val p = QuestionParser()
        assertEquals(gapAhead, p.parse("gap ahead"))
        assertEquals(gapBehind, p.parse("and behind"))
        assertEquals(gapBehind, p.parse("what's the gap"))
        assertEquals(catchAhead, p.parse("am i catching him"))
        assertEquals(catchBehind, p.parse("and behind"))
        assertEquals(catchBehind, p.parse("is the gap closing"))
    }

    @Test fun frontAfterTheCarBehind() {
        val p = QuestionParser()
        for (said in listOf("gap front", "how far is the guy front")) {
            assertEquals(gapBehind, p.parse("gap behind"))
            assertEquals(said, gapAhead, p.parse(said))
        }
    }

    @Test fun shortFollowUpsAndLosingTime() {
        val p = QuestionParser()
        assertEquals(gapBehind, p.parse("gap behind"))
        assertEquals(gapAhead, p.parse("and front"))
        assertEquals(catchAhead, p.parse("am i catching him"))
        assertEquals(catchAhead, p.parse("is he losing time"))
        assertEquals(catchBehind, p.parse("is he catching me"))
        assertEquals(catchBehind, p.parse("is he losing time"))
        // After a question about something else, "the front" could be the wing or the tyres
        p.parse("how are my tyres")
        assertEquals(Heard.Unknown, p.parse("and front"))
    }

    @Test fun otherQuestionsLeaveTheCarAlone() {
        val p = QuestionParser()
        p.parse("gap ahead")
        p.parse("am i behind on fuel")
        assertEquals(gapAhead, p.parse("what's the gap"))
        p.parse("gap behind")
        assertEquals(ask(Topic.CAR_TYRES, Target.BEHIND), p.parse("what tyres is he on"))
    }

    @Test fun resetForgets() {
        val p = QuestionParser()
        p.parse("is he catching me")
        p.reset()
        assertEquals(gapAhead, p.parse("gap"))
        p.parse("is he catching me")
        p.reset()
        assertEquals(gapBehind, p.parse("and behind"))
    }

    @Test fun theRecogniserIsGivenWholeQuestions() {
        assertTrue("how much am i gaining on the car ahead" in HEARD_PHRASES)
        assertTrue("what's the best lap of hamilton" in HEARD_PHRASES)
        assertTrue("tyres" in HEARD_PHRASES && "[unk]" in HEARD_PHRASES)
        // The speech model doesn't know these, and would skip the word
        assertTrue(HEARD_PHRASES.none { "hamilton's" in it || "ahead's" in it || "teammate's" in it })
    }

    // The PC reads these numbers off the wire.
    @Test fun codesMatchThePc() {
        assertEquals((1..48).toList(), Topic.entries.map { it.code })
        assertEquals(
            "GAP CATCHING POSITION LAPS_LEFT TYRES TYRE_TEMPS TYRE_AGE LAST_LAP BEST_LAP SECTOR_LOSS FUEL BATTERY FLAGS RAIN DAMAGE SUMMARY PIT_WINDOW PIT_REJOIN CAR_TYRES PENALTIES " +
                "CAR_REPORT CAR_PACE CAR_SECTORS CAR_BATTERY STOPS CAR_PENALTIES CAR_DAMAGE CAR_BEST FASTEST_LAP FIELD_TYRES " +
                "STOPS_AHEAD UNDERCUT NEXT_TYRE DELTA SECTOR_TIMES BEST_SECTORS PLACES BRAKES ENGINE TRACK_TEMP DRS " +
                "CARS_RUNNING LAP_VALID PRESSURES TRAFFIC PACE PIT_TIME SECTOR_GAIN",
            Topic.entries.joinToString(" ") { it.name },
        )
        assertEquals((0..8).toList(), listOf("NONE", "AHEAD", "BEHIND", "FRONT_LEFT", "FRONT_RIGHT", "REAR_LEFT", "REAR_RIGHT",
            "LEADER", "TEAMMATE").map { Target.named(it).code })
        assertEquals(35, Target.position(3).code)
        assertEquals(71, Target.driver(7).code)
    }

    @Test fun recogniserKnowsEveryWord() {
        val said = cases.flatMap { it.second }.flatMap { it.split(" ") }
            .filter { it.isNotEmpty() && it != "banana" && it != "[unk]" }
        assertEquals(emptySet<String>(), said.toSet() - RACE_WORDS.toSet())
        assertEquals(RACE_WORDS.distinct(), RACE_WORDS)
        assertTrue(RACE_WORDS.all { Regex("[a-z']+").matches(it) })
    }
}
