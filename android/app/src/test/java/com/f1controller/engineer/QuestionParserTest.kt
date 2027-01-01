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
        "what's the gap to the car ahead", "how far is the guy in front", "gap", "what's the gap",
        "how far behind am i", "how far is he ahead of me", "how close is the car in front", "[unk] gap [unk] ahead",
        "can i have the gap ahead", "am i close to the car ahead", "how far am i from the guy in front", "and in front",
        "how far am i behind him",
    ),
    gapBehind to listOf(
        "gap behind", "who's close behind me how far", "how far ahead am i", "what's the gap to the guy behind",
        "is it quiet behind",
    ),
    catchAhead to listOf(
        "am i catching him", "am i gaining on the car ahead", "is he pulling away", "tell me if i'm catching him",
        "am i closing",
    ),
    catchBehind to listOf(
        "is he catching me", "am i pulling away", "is the car behind closing", "is he gaining on me",
        "am i getting caught",
    ),
    ask(Topic.POSITION) to listOf("what position am i in", "where am i", "what place are we"),
    ask(Topic.LAPS_LEFT) to listOf(
        "how many laps left", "how many laps to go", "is this the last lap", "what lap are we on", "how long to go",
        "is it the final lap", "what lap is it",
    ),
    ask(Topic.TYRES) to listOf(
        "how are my tyres", "how are my tires", "how are the tyres holding up", "copy that how are my tyres",
        "how's the front left tyre", "do i need to save my tyres", "how's the front left", "how's the front left looking", "how's the rear right",
    ),
    ask(Topic.TYRE_TEMPS) to listOf("tyre temperatures", "what are my tire temps", "are the tyres too hot"),
    ask(Topic.TYRE_AGE) to listOf("how old are these tyres", "what's the tyre age", "how many laps on these tyres"),
    ask(Topic.LAST_LAP) to listOf("what was my last lap", "last lap time", "how was that lap", "what is my last lap",
        "how did that lap go", "what did i do on the last lap"),
    ask(Topic.BEST_LAP) to listOf("my best lap", "what's my best time"),
    ask(Topic.SECTOR_LOSS) to listOf("where am i losing time", "how was that sector", "which sector am i losing in"),
    ask(Topic.FUEL) to listOf(
        "do i need to save fuel", "am i behind on fuel", "how's the fuel", "do i need to lift and coast",
    ),
    ask(Topic.BATTERY) to listOf("how much battery", "how's the battery looking"),
    ask(Topic.FLAGS) to listOf("is the safety car out", "is there a yellow flag", "is it a virtual safety car"),
    ask(Topic.RAIN) to listOf("is it going to rain", "when is the rain coming", "what's the weather doing"),
    ask(Topic.DAMAGE) to listOf("any damage", "is my front wing broken", "how's the floor"),
    ask(Topic.SUMMARY) to listOf("how are we doing", "how am i doing mate", "give me an update", "how's it going"),
    Heard.SayAgain to listOf("say again", "can you say that again", "repeat that", "come again", "what did you say"),
    Heard.Copy to listOf("copy that", "copy", "roger", "ok got it", "understood mate"),
    Heard.Quiet to listOf("quiet please", "leave me alone", "stop talking", "shut up", "don't talk to me", "be quiet",
        "keep quiet for a bit", "you talk too much"),
    Heard.Talk to listOf("you can talk", "you can talk now", "you can speak again"),
    Heard.NotYet to listOf(
        "when should i pit", "box this lap", "if i pit under this safety car what do i lose",
        "how many laps are left in these tyres", "will these tyres last", "can i make it to the end on these",
        "which tyre next", "track temperature", "what are my brake temperatures", "gap to the leader",
        "what's the gap to p three", "who has the fastest lap", "stay out", "who's out", "safety car delta",
        "who's ahead", "what tyres is he on", "does he have any damage", "where am i losing time to him",
        "what tyres is the car behind on", "where's my teammate", "any penalties", "am i at risk on track limits",
        "when will i catch him", "where will i come out", "should i come in", "undercut or stay out",
        "give me the gap every lap", "stop the gaps", "how is he doing", "how heavy is the rain", "is my pace good",
        "how's the engine", "has he stopped", "what tyre should i go on", "what's the best tyre", "no more gaps",
    ),
    Heard.Unknown to listOf(
        "", "banana", "[unk]", "how are [unk]", "the car", "gap ahead and behind", "why are you so quiet",
        "what are you doing", "my best sector", "you are very quiet", "it's quiet", "what's the gap to the car i'm behind",
    ),
)

class QuestionParserTest {
    @Test fun sentences() {
        val wrong = cases.flatMap { (want, texts) ->
            texts.mapNotNull { t ->
                val got = QuestionParser().parse(t)
                if (got == want) null else "'$t': want $want, got $got"
            }
        }
        assertTrue(wrong.joinToString("\n"), wrong.isEmpty())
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

    @Test fun otherQuestionsLeaveTheCarAlone() {
        val p = QuestionParser()
        p.parse("gap ahead")
        p.parse("am i behind on fuel")
        assertEquals(gapAhead, p.parse("what's the gap"))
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

    // The PC reads these numbers off the wire.
    @Test fun codesMatchThePc() {
        assertEquals((1..16).toList(), Topic.entries.map { it.code })
        assertEquals(
            "GAP CATCHING POSITION LAPS_LEFT TYRES TYRE_TEMPS TYRE_AGE LAST_LAP BEST_LAP SECTOR_LOSS FUEL BATTERY FLAGS RAIN DAMAGE SUMMARY",
            Topic.entries.joinToString(" ") { it.name },
        )
        assertEquals(listOf(0, 1, 2), Target.entries.map { it.code })
    }

    @Test fun recogniserKnowsEveryWord() {
        val said = cases.flatMap { it.second }.flatMap { it.split(" ") }
            .filter { it.isNotEmpty() && it != "banana" && it != "[unk]" }
        assertEquals(emptySet<String>(), said.toSet() - RACE_WORDS.toSet())
        assertEquals(RACE_WORDS.distinct(), RACE_WORDS)
        assertTrue(RACE_WORDS.all { Regex("[a-z']+").matches(it) })
    }
}
