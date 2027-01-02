package com.f1controller.engineer

/** Question numbers, shared with the PC. */
enum class Topic(val code: Int) {
    GAP(1), CATCHING(2), POSITION(3), LAPS_LEFT(4), TYRES(5), TYRE_TEMPS(6), TYRE_AGE(7), LAST_LAP(8),
    BEST_LAP(9), SECTOR_LOSS(10), FUEL(11), BATTERY(12), FLAGS(13), RAIN(14), DAMAGE(15), SUMMARY(16),
    PIT_WINDOW(17), PIT_REJOIN(18), CAR_TYRES(19), PENALTIES(20), CAR_REPORT(21), CAR_PACE(22), CAR_SECTORS(23),
    CAR_BATTERY(24), STOPS(25), CAR_PENALTIES(26), CAR_DAMAGE(27), CAR_BEST(28), FASTEST_LAP(29), FIELD_TYRES(30),
    STOPS_AHEAD(31), UNDERCUT(32), NEXT_TYRE(33), DELTA(34), SECTOR_TIMES(35), BEST_SECTORS(36), PLACES(37),
    BRAKES(38), ENGINE(39), TRACK_TEMP(40), DRS(41), CARS_RUNNING(42), LAP_VALID(43), PRESSURES(44), TRAFFIC(45),
    PACE(46), PIT_TIME(47), SECTOR_GAIN(48)
}

/** A wheel or a car, as the number the PC reads. */
@JvmInline
value class Target(val code: Int) {
    override fun toString() = when {
        code < FIXED.size -> FIXED[code]
        code in 33..54 -> "P${code - 32}"
        else -> DRIVER_WORDS.entries.firstOrNull { it.value == code - 64 }?.key?.uppercase() ?: "$code"
    }

    companion object {
        private val FIXED = listOf("NONE", "AHEAD", "BEHIND", "FRONT_LEFT", "FRONT_RIGHT", "REAR_LEFT", "REAR_RIGHT", "LEADER", "TEAMMATE")
        val NONE = Target(0)
        val AHEAD = Target(1)
        val BEHIND = Target(2)
        val FRONT_LEFT = Target(3)
        val FRONT_RIGHT = Target(4)
        val REAR_LEFT = Target(5)
        val REAR_RIGHT = Target(6)
        val LEADER = Target(7)
        val TEAMMATE = Target(8)
        fun position(p: Int) = Target(32 + p)
        /** [id] is the game's own driver number. */
        fun driver(id: Int) = Target(64 + id)
        fun named(name: String) = Target(FIXED.indexOf(name).also { require(it >= 0) { name } })
    }
}

/** The F1 2021 drivers by the names the speech model knows; some surnames aren't in it, so those go by first name. */
val DRIVER_WORDS: Map<String, Int> = linkedMapOf(
    "hamilton" to 7, "lewis" to 7, "valtteri" to 15, "max" to 9, "perez" to 14, "sergio" to 14, "leclerc" to 58, "charles" to 58,
    "sainz" to 0, "carlos" to 0, "norris" to 54, "lando" to 54, "daniel" to 2, "vettel" to 13, "sebastian" to 13,
    "stroll" to 19, "lance" to 19, "alonso" to 3, "fernando" to 3, "esteban" to 17, "pierre" to 59, "yuki" to 94,
    "raikkonen" to 6, "kimi" to 6, "antonio" to 74, "russell" to 50, "george" to 50, "nicholas" to 63,
    "schumacher" to 81, "mick" to 81, "nikita" to 79, "button" to 109, "jenson" to 109,
)

val NUMBERS = ("one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen " +
    "seventeen eighteen nineteen twenty").split(" ") + listOf("twenty one", "twenty two")

sealed interface Heard {
    data class Ask(val topic: Topic, val target: Target) : Heard
    object SayAgain : Heard
    object Copy : Heard
    object Quiet : Heard
    object Talk : Heard
    object NotYet : Heard
    object Unknown : Heard
}

/** Every word the recogniser may return: the question database's, the parser's own and everyday filler. */
val RACE_WORDS: List<String> by lazy {
    (MORE_WORDS + DRIVER_WORDS.keys + RaceQuestions.phrases.flatMap { it.text.split(" ") }).distinct()
}

/**
 * What the recogniser is told to expect. Whole questions teach it which words go together, so it mishears far
 * less than with the words alone; the single words still let it hear a question put another way.
 */
val HEARD_PHRASES: List<String> by lazy { (RaceQuestions.phrases.map { it.text } + RACE_WORDS + "[unk]").distinct() }

private val MORE_WORDS: List<String> = """
    gap interval ahead behind front guy car him he his he's their they me i i'm i'll am
    catch catching caught closing gaining pulling away getting being far close
    position place places p where lap laps left remaining many go long final last previous time times
    tyre tyres tire tires rubber grip wear worn temperature temperatures temps temp hot cold overheating old age
    best sector sectors losing lose lost fuel save saving lift coast battery charge deployment
    safety virtual flag flags yellow red blue rain raining rainy weather wet forecast damp
    damage damaged broken wing floor diffuser
    how doing looking going status update report
    say again repeat what did copy roger understood got thanks ok okay
    quiet silence shut up leave alone stop talking talk speak don't no not why
    pit pits pitting pitted box boxing undercut teammate leader leading lead penalty penalties warnings
    warning limits delta fastest engine gearbox brake brakes stopped traffic latest heavy pace strategy next
    intermediates wets stay out come in who who's when make end finish part half every gaps much life longer
    survive number need will can which should risk good more keep did very
    a an the is are was were be it it's of on to at for and or my your you we us our do does has have had if this
    that these those them under with about from now then just so very too there here some any can't
    what's where's how's who'll mate yeah yes please tell give let know bit right
    track holding coming left rear
    we're they're still back clear closer race done end enough gain energy ers drs fault few didn't sorry hear get
    seconds push caught want until by safe been anyone anybody rejoin plan planned drop stops stopping
    new another
    zero one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen
    seventeen eighteen nineteen twenty thirty forty fifty sixty seventy eighty ninety hundred
""".trim().split(Regex("\\s+")).distinct()

// Answers the engineer doesn't have yet, whatever else the sentence says.
private val NOT_YET = setOf("heavy", "places")
private val INTERS = setOf("inter", "intermediate", "intermediates", "wets")
private val EVERYONE = setOf("everyone", "everybody", "others", "all", "else")
private val PIT = setOf("pit", "pits", "pitting", "pitted", "box", "boxing", "strategy", "rejoin")
// Over game noise "the" is often heard as "he". Before one of these it can only have been "the".
private val AFTER_THE = setOf(
    "tyre", "tyres", "tire", "tires", "gap", "fuel", "battery", "front", "rear", "car", "guy", "lap", "safety",
    "weather", "rain", "damage", "leader", "track", "undercut", "engine", "temperature", "temperatures", "pit", "pits", "race", "best", "yellow", "red",
)
private val COPY = setOf("copy", "roger", "understood", "got", "thanks", "ok", "okay")
private val COPY_FILLER = COPY + setOf("that", "it", "mate", "yeah", "yes")
// "you are very quiet" is a remark, not an order to stop the calls.
private val QUIET = setOf("quiet", "silence")
// Words a mute order can carry, so "shut up for the last lap" isn't read as a lap question.
private val MUTE_FILLER = QUIET + setOf(
    "shut", "up", "leave", "me", "alone", "stop", "talking", "talk", "speak", "don't", "no", "not", "can't", "much",
    "i", "to", "too", "please", "be", "keep", "stay", "now", "right", "just", "ok", "okay", "mate", "yeah", "you",
    "can", "for", "a", "bit", "on", "until", "the", "last", "few", "lap", "laps",
)
private val RAIN = setOf("rain", "raining", "rainy", "weather", "wet", "damp", "forecast")

// The team talking about itself or the other car is the same question.
private val SAME = mapOf(
    "we" to "i", "us" to "me", "our" to "my", "we're" to "i'm", "they" to "he", "they're" to "he", "their" to "his",
)

// A second question after "and" starts with one of these; "lift and coast" and "ahead and behind" don't.
private val ASKS = setOf("how", "what", "where", "when", "who", "is", "am", "are", "do", "does", "any", "can", "will",
    "should", "have", "has")

/** Matches on topic words, not whole sentences. When two readings are possible, says so rather than guess. */
class QuestionParser {
    private var lastTopic: Topic? = null
    private var lastTarget: Target? = null

    fun reset() {
        lastTopic = null
        lastTarget = null
    }

    fun parse(text: String): Heard {
        // "don't stop talking" is the opposite of "stop talking"
        val said = text.lowercase().replace("don't stop", "keep")
            // That "me" isn't somebody being caught
            .replace("tell me", "tell").split(' ')
            .filter { it.isNotEmpty() && it != "[unk]" }
            .let { all -> all.filterIndexed { i, w ->
                w != "he" || all.getOrNull(i + 1) !in AFTER_THE || all.getOrNull(i - 1) in setOf("did", "does", "will", "should") } }
            .map { it.removeSuffix("'s") }
            .map { if (it == "tire" || it == "tires") it.replace("i", "y") else it }
            .map { SAME[it] ?: it }
        // Two questions in one breath: answer the first.
        val and = said.indexOf("and")
        if (and > 0 && said.getOrNull(and + 1) in ASKS) {
            val first = understand(said.take(and))
            if (first is Heard.Ask) return first
        }
        return understand(said)
    }

    private fun understand(said: List<String>): Heard {
        val words = said.toSet()
        wholeSentence(words)?.let { return it }
        val wheel = wheelOf(said)
        val named = namedCar(said)
        wholeRace(words, named, wheel)?.let { return it }
        pitTopic(words, named)?.let { return it }
        if (notYet(words)) return Heard.NotYet
        val topic = topicOf(words)
        carTopic(words, named, topic)?.let { return it }
        if (topic == null) return command(words)

        if (topic != Topic.GAP && topic != Topic.CATCHING) {
            // "am i behind on fuel" is about us; "what tyres is he on" is about another car.
            val ours = topic == Topic.FUEL || topic == Topic.BATTERY || topic == Topic.FLAGS || topic == Topic.RAIN
            val otherCar = words.any("he", "him", "his", "their", "they", "guy") ||
                (!ours && (words.any("ahead", "behind") || wheel == null && words.all("in", "front")))
            if (otherCar) {
                return about(OF_CAR[topic].takeIf { wheel == null } ?: return Heard.NotYet, pronoun(words))
            }
            lastTopic = topic
            val oneWheel = wheel.takeIf { topic == Topic.TYRES || topic == Topic.TYRE_TEMPS }
            return Heard.Ask(topic, oneWheel ?: Target.NONE)
        }

        // Wheels and wings are gone by now, so "front" is the car in front.
        val ahead = words.any("ahead", "front")
        // "how far back", but not "come back to me with the gap".
        val behind = "behind" in words ||
            "back" in words && words.any("gap", "far", "close") && !words.any("come", "get")
        if (ahead && behind) return Heard.Unknown
        val side = when {
            ahead -> Target.AHEAD
            behind -> Target.BEHIND
            else -> null
        }
        val iAm = words.any("i'm", "i'll") || "i" in words && words.any("am", "are", "can", "have")
        // "how far behind am i" measures us, so it means the car ahead. "gap ahead" or "the car ahead" name the car,
        // and "what have i got behind" or "how far behind he is" aren't about us at all.
        val aboutUs = topic == Topic.GAP && side != null && words.any("i", "i'm") && "he" !in words &&
            words.any("far", "close", "back", "him", "am", "are", "i'm") &&
            // "are we ok behind" and "have we got anyone close behind" ask what's there; "how far behind" measures us.
            (words.any("how", "far") || !words.any("ok", "okay", "good", "safe", "clear", "have", "got", "anyone", "anybody"))
        // "behind the guy" measures us from him, "the guy behind" names him.
        val fromCar = said.zipWithNext().any { (a, b) ->
            (a == "behind" || a == "ahead") && b in setOf("the", "that", "this", "of")
        }
        val carNamed = !fromCar && (words.any("gap", "gaps", "interval", "car", "guy", "clear") || words.all("the", "one") ||
            "him" !in words && ("from" in words || words.all("to", "the")))
        // "the car i'm behind" could be read either way.
        if (aboutUs && carNamed && "i'm" in words) return Heard.Unknown
        val target = when {
            aboutUs && !carNamed -> if (side == Target.AHEAD) Target.BEHIND else Target.AHEAD
            side != null -> side
            topic == Topic.CATCHING -> chased(words, iAm) ?: lastTarget ?: Target.AHEAD
            else -> lastTarget ?: Target.AHEAD
        }
        return about(topic, target)
    }

    private fun about(topic: Topic, car: Target): Heard {
        lastTopic = topic
        lastTarget = car
        return Heard.Ask(topic, car)
    }

    /** "He" is the car last talked about. */
    private fun pronoun(w: Set<String>) = when {
        "behind" in w -> Target.BEHIND
        w.any("ahead", "front") -> Target.AHEAD
        else -> lastTarget ?: Target.AHEAD
    }

    /** The leader, the teammate, "p three" or a driver by name. */
    private fun namedCar(said: List<String>): Target? {
        said.firstNotNullOfOrNull { DRIVER_WORDS[it] }?.let { return Target.driver(it) }
        if ("teammate" in said) return Target.TEAMMATE
        if ("leader" in said) return Target.LEADER
        return said.indices.filter { said[it] == "p" || said[it] == "position" }.firstNotNullOfOrNull { p ->
            // "twenty one" before "twenty"
            listOf(2, 1).map { NUMBERS.indexOf(said.drop(p + 1).take(it).joinToString(" ")) }.firstOrNull { it >= 0 }
        }?.let { Target.position(it + 1) }
    }

    /** The race as a whole, and parts of our car no other topic covers; null when it's about something else. */
    private fun wholeRace(w: Set<String>, named: Target?, wheel: Target?): Heard? {
        val tyres = w.any("tyre", "tyres", "compound")
        val hot = w.any("temperature", "temperatures", "temps", "temp", "hot", "cold")
        val pit = w.any { it in PIT && it != "strategy" && it != "rejoin" }
        val stop = pit || w.any("stop", "stops", "stopped")
        val he = w.any("he", "him", "his", "guy")
        val me = w.any("i", "i'm", "me", "my")
        val side = w.any("ahead", "behind", "front")
        val dry = w.any { it in INTERS } || w.any("hards", "mediums") && "or" in w
        return when {
            "undercut" in w -> about(Topic.UNDERCUT, named ?: when {
                "me" in w || "risk" in w -> Target.BEHIND
                else -> pronoun(w)
            })
            "delta" in w || w.any("up", "down") && ("best" in w || w.all("up", "down")) && !w.any("shut") ||
                w.all("this", "lap") && "how" in w || w.all("this", "lap", "good") && !w.any("count", "valid") -> ask(Topic.DELTA)
            "drs" in w -> ask(Topic.DRS)
            w.any("brake", "brakes") -> ask(Topic.BRAKES)
            w.any("engine", "gearbox") -> ask(Topic.ENGINE)
            w.any("pressure", "pressures") -> Heard.Ask(Topic.PRESSURES, wheel ?: Target.NONE).also { lastTopic = Topic.PRESSURES }
            w.any("track", "air") && hot && !tyres -> ask(Topic.TRACK_TEMP)
            "traffic" in w || w.all("on", "track") && w.any("who", "near") -> ask(Topic.TRAFFIC)
            w.any("valid", "deleted", "count") -> ask(Topic.LAP_VALID)
            tyres && w.any { it in EVERYONE } || "on" in w && w.any("everyone", "everybody") ||
                w.all("all", "on") && w.any("ahead", "front") || tyres && "cars" in w ->
                Heard.Ask(Topic.FIELD_TYRES, if (w.any("ahead", "front")) Target.AHEAD else Target.NONE).also { lastTopic = Topic.FIELD_TYRES }
            stop && ("who" in w && "out" !in w || w.any("everyone", "everybody", "cars")) || w.all("real", "position") -> ask(Topic.STOPS_AHEAD)
            w.any("retired", "crashed") || w.all("who", "out") && "come" !in w && !pit || "cars" in w && w.any("many", "left", "running") ->
                ask(Topic.CARS_RUNNING)
            // What goes on at the next stop, as opposed to when it is.
            !he && named == null && (dry ||
                tyres && (w.any("next", "putting", "going", "take", "best") || "should" in w && "save" !in w ||
                    "need" in w && !w.any("save", "new") || pit && w.any("what", "which")) ||
                // "should i come in, it's raining"
                "should" in w && w.any("come", "box", "pit") && w.any { it in RAIN }) -> ask(Topic.NEXT_TYRE)
            pit && w.any("was", "long") && !w.any("when", "stay") && "will" !in w || w.all("stop", "was") -> ask(Topic.PIT_TIME)
            w.any("grid", "start") || w.any("places", "positions") && !pit && "will" !in w && w.any("gained", "made", "lost", "up") ->
                ask(Topic.PLACES)
            w.any("ideal", "theoretical", "possible") || w.any("best", "fastest") && w.any("sector", "sectors") || w.all("fast", "can", "go") ->
                ask(Topic.BEST_SECTORS)
            "sectors" in w && w.any("what", "were") && !w.any("losing", "lose") || "sector" in w && w.any("times") -> ask(Topic.SECTOR_TIMES)
            named == null && !he && !side && "where" !in w && (w.any("fastest", "quickest") && ("my" !in w || "who" in w)) -> ask(Topic.FASTEST_LAP)
            named == null && !he && !side && "car" !in w &&
                ("pace" in w && me || "pace" in w && w.size <= 2 || "enough" in w && w.any("quick", "fast")) -> ask(Topic.PACE)
            "car" in w && w.any("how", "ok", "okay") && w.all { it in setOf("how", "is", "the", "my", "car", "ok", "okay", "looking") } ->
                ask(Topic.DAMAGE)
            w.all("track", "clear") -> ask(Topic.FLAGS)
            else -> null
        }
    }

    /** A question about another car; null when it's about us, or about the gap to the next car. */
    private fun carTopic(w: Set<String>, named: Target?, topic: Topic?): Heard? {
        val he = w.any("he", "him", "his")
        val side = w.any("ahead", "behind") || w.all("in", "front")
        val neighbour = side && w.any("car", "guy") || he
        val fight = w.any("attack", "overtake", "defend", "compare")
        if (named == null && !neighbour && !fight && !("who" in w && (side || w.any("catching", "leading", "winning", "lead", "first")))) return null
        // "how are my tyres" with a stray name on the end
        if (named != null && named != Target.TEAMMATE && "my" in w && topic != null && OF_CAR[topic] != null) return null
        val leading = named == null && w.any("leading", "winning", "lead", "first") && !w.any("i", "i'm", "he")
        val car = named ?: if (leading) Target.LEADER else if (
            w.all("who", "me", "catching") || "defend" in w || w.all("he", "attack")) Target.BEHIND else pronoun(w)
        val faster = w.any("faster", "quicker", "slower")
        val timeTo = w.any("losing", "lose", "gaining", "gain", "lost") && "where" in w
        return when {
            faster && w.any("where", "sector", "sectors") || timeTo || fight ||
                "sector" in w && w.any("losing", "lose", "gaining") -> about(Topic.CAR_SECTORS, car)
            "who" in w && !w.any("gap", "far", "close") -> about(Topic.CAR_REPORT, car)
            // "can i make it on fuel" is ours whoever is ahead
            topic == Topic.FUEL || topic == Topic.FLAGS || topic == Topic.RAIN -> null
            faster || "pace" in w || "fast" in w || w.all("lap", "times") || topic == Topic.LAST_LAP -> about(Topic.CAR_PACE, car)
            w.all("what", "on") && (topic == null || topic == Topic.POSITION) -> about(Topic.CAR_TYRES, car)
            w.any("position", "place") -> about(Topic.CAR_REPORT, car)
            topic == Topic.GAP || topic == Topic.CATCHING -> when {
                named != null -> about(topic, named)
                w.any("gap", "interval", "catch", "catching", "caught", "closing", "closer", "gaining", "pulling", "far", "close",
                    "gain", "losing", "lose", "lost") -> null
                "update" in w || "about" in w || "doing" in w || "how" in w || "where" in w -> about(Topic.CAR_REPORT, car)
                "on" in w && "what" in w -> about(Topic.CAR_TYRES, car)
                else -> null
            }
            topic != null && OF_CAR[topic] != null -> about(OF_CAR.getValue(topic), car)
            topic != null -> null
            w.any("where", "how", "update", "about", "position") || "what" in w && "doing" in w -> about(Topic.CAR_REPORT, car)
            // A name on its own; among words that make no sense it was probably misheard
            named != null && (w.size == 1 || "out" in w) -> about(Topic.CAR_REPORT, named)
            else -> null
        }
    }

    /** Short phrases whose words would otherwise look like a topic. Every word has to fit, or it isn't one. */
    private fun wholeSentence(w: Set<String>): Heard? {
        fun only(vararg words: String) = w.all { it in words }
        val mute = w.any { it in QUIET } || w.all("shut", "up") || w.all("leave", "alone") ||
            w.any("talk", "talking", "speak") && w.any("stop", "don't", "no", "not", "can't", "much")
        val missed = (w.any("didn't") || w.all("did", "not")) && w.any("catch", "hear", "get")
        return when {
            mute && MUTE_FILLER.containsAll(w) -> Heard.Quiet
            missed && only("i", "didn't", "did", "not", "catch", "hear", "get", "that", "sorry", "it", "you", "what",
                    "say", "again", "mate", "the", "last", "bit") ||
                w.all("what", "was", "that") && only("what", "was", "that", "sorry", "mate") -> Heard.SayAgain
            // "i didn't catch him" is not a request to repeat, nor a question we can read.
            missed -> Heard.Unknown
            w.all("what", "latest") && only("what", "the", "latest", "mate", "then", "so", "is") -> ask(Topic.SUMMARY)
            "i" in w && w.any("lead", "leading", "leader") &&
                only("am", "are", "i", "in", "still", "lead", "leading", "leader", "the", "race", "now", "mate") ->
                ask(Topic.POSITION)
            // "on" gets dropped
            (w.any("am", "are") && "i" in w || "i'm" in w || w.all("i", "on")) && w.all("last", "lap") &&
                only("am", "are", "i", "i'm", "on", "the", "my", "last", "final", "lap", "now", "yet", "mate") -> ask(Topic.LAPS_LEFT)
            else -> null
        }
    }

    /** Which car "catching" or "pulling away" is about, from who is doing it to whom. */
    private fun chased(w: Set<String>, iAm: Boolean): Target? {
        val car = when {
            "being" in w || "caught" in w && (w.any("get", "getting") || w.any("am", "are") && "him" !in w) -> Target.BEHIND
            // He loses time to us or to anybody: no clue which car he is.
            "he" in w && "i" !in w && w.any("losing", "lose", "lost") -> return null
            iAm -> Target.AHEAD
            w.any("he", "me") -> Target.BEHIND
            w.any("i", "him") -> Target.AHEAD
            else -> return null
        }
        if (!w.any("pulling", "away")) return car
        return if (car == Target.AHEAD) Target.BEHIND else Target.AHEAD
    }

    /** "Rear right", said as two words together; null for none or more than one. */
    private fun wheelOf(said: List<String>): Target? = said.zipWithNext().mapNotNull { (end, side) ->
        when {
            end == "front" && side == "left" -> Target.FRONT_LEFT
            end == "front" && side == "right" -> Target.FRONT_RIGHT
            (end == "rear" || end == "back") && side == "left" -> Target.REAR_LEFT
            (end == "rear" || end == "back") && side == "right" -> Target.REAR_RIGHT
            else -> null
        }
    }.distinct().singleOrNull()

    /** When to stop, or where a stop would put us; null when the sentence isn't about a stop. */
    private fun pitTopic(w: Set<String>, named: Target?): Heard? {
        val rain = w.any { it in RAIN }
        val lap = w.any("lap", "laps")
        val out = "out" in w && "stay" !in w
        val stop = w.any("stop", "stops", "stopping", "stopped") && !rain && !w.any("gap", "gaps", "talking", "talk") &&
            w.any("when", "next", "need", "should", "plan", "planned", "many", "i'm", "i", "another", "he", "did", "has")
        val latest = "latest" in w && "time" !in w && (lap || w.any("go", "can", "stop"))
        val about = w.any { it in PIT } || stop || "window" in w || w.any("plan") || latest || w.all("stay", "out") && w.none { it in QUIET } ||
            w.any("come", "coming") && (out || "in" in w) && !rain && "safety" !in w
        if (!about) return null
        val otherCar = named != null || "i" !in w && "i'm" !in w &&
            (w.any("he", "him", "his", "guy", "ahead", "behind") || w.all("in", "front"))
        return when {
            otherCar && (named == null || "come" !in w && "rejoin" !in w) -> when {
                w.any("penalty", "penalties", "damage", "tyre", "tyres") -> null
                else -> about(Topic.STOPS, named ?: pronoun(w))
            }
            "i" in w && w.any("have", "did", "done", "pitted", "stopped") && !w.any("if", "again", "to", "will") -> ask(Topic.STOPS)
            rain || "was" in w -> Heard.NotYet
            out || w.any("rejoin", "position", "place", "places", "lose", "losing", "drop", "where") ->
                ask(Topic.PIT_REJOIN)
            else -> ask(Topic.PIT_WINDOW)
        }
    }

    private fun ask(topic: Topic): Heard {
        lastTopic = topic
        return Heard.Ask(topic, Target.NONE)
    }

    private fun notYet(w: Set<String>): Boolean {
        val tyres = w.any("tyre", "tyres", "these", "them")
        val gap = w.any("gap", "gaps", "far", "close")
        val rain = w.any { it in RAIN }
        return w.any { it in NOT_YET } ||
            "come" in w && w.any("out", "in") && (!rain || "should" in w) ||
            // Fuel to the finish and laps to the finish we do know.
            "finish" in w && !tyres && !w.any("fuel", "lap", "laps", "far", "long", "close") ||
            w.all("make", "end") && "fuel" !in w && !tyres ||
            "sector" in w && w.any("part", "half") ||
            w.any("gap", "gaps") && w.any("stop", "every", "more", "number") ||
            w.all("what", "time", "need")
    }

    /** First match wins, so the specific topics come before the general ones. */
    private fun topicOf(w: Set<String>): Topic? {
        val tyres = w.any("tyre", "tyres", "rubber", "compound")
        val lap = w.any("lap", "laps")
        val rain = w.any { it in RAIN }
        val pace = w.any("losing", "lose", "lost", "gaining", "gain")
        // How long they'll last: nobody knows, but their age and wear are what the driver needs to judge it.
        val these = tyres || w.any("these", "them")
        val tyreLife = these && "done" !in w && (
            "left" in w && w.any("lap", "laps", "life") || w.any("longer", "survive", "make", "finish") ||
                "laps" in w && w.any("can", "will") || "last" in w && w.any("will", "can", "long"))
        return when {
            tyreLife && !w.any("fuel", "lift") -> Topic.TYRES
            w.any("penalty", "penalties", "warning", "warnings", "limits") -> Topic.PENALTIES
            w.any("temperature", "temperatures", "temps", "temp") ||
                (tyres || w.any("front", "rear") && w.any("left", "right")) && w.any("hot", "cold", "overheating") -> Topic.TYRE_TEMPS
            (tyres || "these" in w) && w.any("old", "age") ||
                (tyres || "these" in w) && ("laps" in w && w.any("on", "done") || w.all("long", "been")) -> Topic.TYRE_AGE
            // Before tyres: "is my front left damaged" is about the damage.
            w.any("damage", "damaged", "broken") -> Topic.DAMAGE
            w.any("battery", "charge", "deployment", "energy", "ers") -> Topic.BATTERY
            tyres || w.any("grip", "wear", "worn") ||
                w.any("front", "rear") && w.any("left", "right") && "in" !in w -> Topic.TYRES
            w.any("fuel", "save", "saving", "lift") -> Topic.FUEL
            // "the red car" is a car, not a flag
            w.any("safety", "virtual", "flag", "flags") ||
                w.any("yellow", "red", "blue") && !w.any("car", "guy") -> Topic.FLAGS
            rain || "dry" in w -> Topic.RAIN
            w.any("wing", "floor", "diffuser") -> Topic.DAMAGE
            // "gaining time" is about lap time; with a car named it's the same as catching it.
            // "where am i gaining" looks back at the lap; "where can i gain" asks where the time is
            ("where" in w || w.all("which", "sector")) && w.any("gaining", "gain", "gained", "faster", "fastest", "quicker", "quickest", "quick") &&
                !w.any("can", "could", "should", "losing") && !w.any("ahead", "behind", "front", "him", "he") -> Topic.SECTOR_GAIN
            "improve" in w || "where" in w && "can" in w && w.any("faster", "fastest", "quicker", "quickest") -> Topic.SECTOR_LOSS
            (pace || w.any("slow", "slower", "find")) && w.any("where", "sector", "sectors") -> Topic.SECTOR_LOSS
            pace && w.any("ahead", "behind", "front", "him", "he") -> Topic.CATCHING
            w.any("sector", "sectors") && !w.any("best", "fastest") || pace && "time" in w ||
                "much" in w && w.any("losing", "lose", "lost") -> Topic.SECTOR_LOSS
            w.any("far", "close", "long") && w.any("end", "finish") -> Topic.LAPS_LEFT
            w.all("time", "left") || lap && (w.any("left", "remaining", "many", "final") || w.all("to", "go")) ||
                w.all("how", "long") && w.any("left", "go") ||
                w.all("how", "far", "go") ||
                // "is this the last lap", as opposed to "what is my last lap".
                lap && w.all("is", "last") && w.any("this", "it") && ("my" !in w || "this" in w && !w.any("what", "time")) ||
                "lap" in w && "what" in w && w.any("on", "i", "it", "this") &&
                    !w.any("time", "last", "that", "did", "was") -> Topic.LAPS_LEFT
            w.any("best", "fastest") && !w.any("sector", "sectors") -> Topic.BEST_LAP
            lap && w.any("last", "previous", "time", "times", "was", "did") || "pace" in w -> Topic.LAST_LAP
            w.any("catch", "catching", "caught", "closing", "closer", "gaining", "pulling") -> Topic.CATCHING
            w.any("gap", "interval", "far", "close") -> Topic.GAP
            // A bare "and behind" carries on from the last car question.
            w.any("ahead", "behind") || w.all("in", "front") ||
                "front" in w && (lastTopic == Topic.GAP || lastTopic == Topic.CATCHING) ->
                if (lastTopic == Topic.CATCHING) Topic.CATCHING else Topic.GAP
            w.any("position", "place", "p") || w.all("where", "i") && w.any("am", "are") -> Topic.POSITION
            w.any("status", "update", "report", "happening") || w.all("talk", "through") || w.all("what", "going") ||
                "how" in w && w.any("doing", "looking", "going") -> Topic.SUMMARY
            else -> null
        }
    }

    /** Only reached when no topic matched, so "copy that, how are my tyres" is about tyres. */
    private fun command(w: Set<String>): Heard {
        val talking = w.any("talk", "talking", "speak")
        return when {
            // "he" has no topic here: it's a question about another car that we can't answer.
            w.any("he", "him", "his") -> Heard.NotYet
            "why" in w -> Heard.Unknown
            w.all("shut", "up") || w.all("leave", "alone") ||
                talking && w.any("stop", "don't", "no", "not", "can't", "much") -> Heard.Quiet
            talking || "updated" in w -> Heard.Talk
            "repeat" in w || "again" in w && w.any("say", "come", "that", "what") ||
                w.all("what", "say") -> Heard.SayAgain
            w.any { it in COPY } && COPY_FILLER.containsAll(w) -> Heard.Copy
            else -> Heard.Unknown
        }
    }

    private companion object {
        /** What a question about our own car becomes when it's about another one. */
        val OF_CAR = mapOf(
            Topic.TYRES to Topic.CAR_TYRES, Topic.TYRE_AGE to Topic.CAR_TYRES, Topic.BATTERY to Topic.CAR_BATTERY,
            Topic.DAMAGE to Topic.CAR_DAMAGE, Topic.PENALTIES to Topic.CAR_PENALTIES, Topic.LAST_LAP to Topic.CAR_PACE,
            Topic.BEST_LAP to Topic.CAR_BEST, Topic.SECTOR_LOSS to Topic.CAR_SECTORS, Topic.POSITION to Topic.CAR_REPORT,
            Topic.SUMMARY to Topic.CAR_REPORT,
        )
    }

    private fun Set<String>.any(vararg words: String) = words.any { it in this }
    private fun Set<String>.all(vararg words: String) = words.all { it in this }
}
