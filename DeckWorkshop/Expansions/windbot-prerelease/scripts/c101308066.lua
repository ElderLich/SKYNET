--最後の賭け
local s,id,o=GetID()
function s.initial_effect(c)
	aux.AddCodeList(c,40235813,74677422)
	--Activate
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_FUSION_SUMMON)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetHintTiming(0,TIMINGS_CHECK_MONSTER+TIMING_BATTLE_START+TIMING_END_PHASE)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
	--dice search
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetCategory(CATEGORY_DICE+CATEGORY_TOHAND+CATEGORY_SEARCH)
	e2:SetType(EFFECT_TYPE_IGNITION)
	e2:SetRange(LOCATION_GRAVE)
	e2:SetCost(aux.bfgcost)
	e2:SetTarget(s.thtg)
	e2:SetOperation(s.thop)
	c:RegisterEffect(e2)
end
function s.oppochk(tp)
	return Duel.GetTurnPlayer()==1-tp and Duel.IsBattlePhase()
end
function s.opfilter(c,e)
	return c:IsFaceup() and c:IsCanBeFusionMaterial() and not c:IsImmuneToEffect(e)
end
function s.filter1(c,e)
	return not c:IsImmuneToEffect(e)
end
function s.filter2(c,e,tp,m,f,chkf)
	return c:IsType(TYPE_FUSION) and aux.IsCodeListed(c,40235813) and (not f or f(c))
		and c:IsCanBeSpecialSummoned(e,SUMMON_TYPE_FUSION,tp,false,false) and c:CheckFusionMaterial(m,nil,chkf)
end
function s.fcheck(tp,sg,fc)
	return sg:FilterCount(Card.IsControler,nil,1-tp)<=1
end
function s.gcheck(tp)
	return function(sg)
		return sg:FilterCount(Card.IsControler,nil,1-tp)<=1
	end
end
function s.apply_code(e,g)
	local tes={}
	for tc in aux.Next(g) do
		local e1=Effect.CreateEffect(e:GetHandler())
		e1:SetType(EFFECT_TYPE_SINGLE)
		e1:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
		e1:SetCode(EFFECT_CHANGE_CODE)
		e1:SetValue(74677422)
		e1:SetReset(RESET_EVENT+RESETS_STANDARD)
		tc:RegisterEffect(e1)
		table.insert(tes,e1)
	end
	return tes
end
function s.reset_code(tes)
	if not tes then return end
	for _,te in ipairs(tes) do
		te:Reset()
	end
end
function s.extramat(e,tp)
	local mg=Duel.GetFusionMaterial(tp):Filter(s.filter1,nil,e)
	local tes=nil
	if s.oppochk(tp) then
		local mg2=Duel.GetMatchingGroup(s.opfilter,tp,0,LOCATION_MZONE,nil,e)
		if mg2:GetCount()>0 then
			mg:Merge(mg2)
			tes=s.apply_code(e,mg2)
			aux.FCheckAdditional=s.fcheck
			aux.GCheckAdditional=s.gcheck(tp)
		end
	end
	return mg,tes
end
function s.clearmat(tes)
	aux.FCheckAdditional=nil
	aux.GCheckAdditional=nil
	s.reset_code(tes)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then
		if FusionSpell then
			s.fs_apply_codes(e,tp)
			local res=s.fs_fusion_effect(e:GetHandler()):GetTarget()(e,tp,eg,ep,ev,re,r,rp,0)
			s.fs_reset_codes()
			return res
		else
			local chkf=tp
			local mg1,tes=s.extramat(e,tp)
			local res=Duel.IsExistingMatchingCard(s.filter2,tp,LOCATION_EXTRA,0,1,nil,e,tp,mg1,nil,chkf)
			s.clearmat(tes)
			if not res then
				local ce=Duel.GetChainMaterial(tp)
				if ce~=nil then
					local fgroup=ce:GetTarget()
					local mg2=fgroup(ce,e,tp)
					local mf=ce:GetValue()
					res=Duel.IsExistingMatchingCard(s.filter2,tp,LOCATION_EXTRA,0,1,nil,e,tp,mg2,mf,chkf)
				end
			end
			return res
		end
	end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_EXTRA)
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	if FusionSpell then
		s.fs_apply_codes(e,tp)
		s.fs_fusion_effect(e:GetHandler()):GetOperation()(e,tp,eg,ep,ev,re,r,rp)
		s.fs_reset_codes()
	else
		local chkf=tp
		local mg1,tes=s.extramat(e,tp)
		local sg1=Duel.GetMatchingGroup(s.filter2,tp,LOCATION_EXTRA,0,nil,e,tp,mg1,nil,chkf)
		s.clearmat(tes)
		local mg3=nil
		local sg2=nil
		local ce=Duel.GetChainMaterial(tp)
		if ce~=nil then
			local fgroup=ce:GetTarget()
			mg3=fgroup(ce,e,tp)
			local mf=ce:GetValue()
			sg2=Duel.GetMatchingGroup(s.filter2,tp,LOCATION_EXTRA,0,nil,e,tp,mg3,mf,chkf)
		end
		if sg1:GetCount()>0 or (sg2~=nil and sg2:GetCount()>0) then
			local sg=sg1:Clone()
			if sg2 then sg:Merge(sg2) end
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
			local tg=sg:Select(tp,1,1,nil)
			local tc=tg:GetFirst()
			if sg1:IsContains(tc) and (sg2==nil or not sg2:IsContains(tc) or ce and not Duel.SelectYesNo(tp,ce:GetDescription())) then
				local mg,tes2=s.extramat(e,tp)
				local mat1=Duel.SelectFusionMaterial(tp,tc,mg,nil,chkf)
				s.clearmat(tes2)
				tc:SetMaterial(mat1)
				Duel.SendtoGrave(mat1,REASON_EFFECT+REASON_MATERIAL+REASON_FUSION)
				Duel.BreakEffect()
				Duel.SpecialSummon(tc,SUMMON_TYPE_FUSION,tp,tp,false,false,POS_FACEUP)
			elseif ce then
				local mat2=Duel.SelectFusionMaterial(tp,tc,mg3,nil,chkf)
				local fop=ce:GetOperation()
				fop(ce,e,tp,tc,mat2)
			end
			tc:CompleteProcedure()
		end
	end
end
function s.thfilter(c)
	return c:IsType(TYPE_MONSTER) and c:IsAbleToHand()
		and (aux.IsCodeListed(c,40235813) or c:IsSetCard(0x3b))
end
function s.thtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.thfilter,tp,LOCATION_DECK,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_DICE,nil,0,tp,2)
end
function s.thop(e,tp,eg,ep,ev,re,r,rp)
	local d1,d2=Duel.TossDice(tp,2)
	if d1+d2<6 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
	local g=Duel.SelectMatchingCard(tp,s.thfilter,tp,LOCATION_DECK,0,1,1,nil)
	if g:GetCount()>0 then
		Duel.SendtoHand(g,nil,REASON_EFFECT)
		Duel.ConfirmCards(1-tp,g)
	end
end
if FusionSpell then
	--"「時の黒魔術師」のカード名が記された融合モンスター１体を融合召喚する"
	function s.fs_fusfilter(c)
		return aux.IsCodeListed(c,40235813)==true
	end
	--"相手バトルフェイズに発動した場合"
	function s.fs_opponents_battle_phase(tp)
		return Duel.GetTurnPlayer()==1-tp and Duel.IsBattlePhase()
	end
	--"相手フィールドの表側表示モンスターも１体まで融合素材とする事ができる"
	function s.fs_pre_select_mat_opponent_location(tc,tp)
		if s.fs_opponents_battle_phase(tp) then
			return LOCATION_MZONE
		else
			return 0
		end
	end
	function s.fs_fcheck(tp,mg,fc)
		return mg:FilterCount(Card.IsControler,nil,1-tp)<=1
	end
	--"（そのカード名は「真紅眼の黒竜」として扱う）": the opponent's face-up monsters are named so while the materials are
	--checked and chosen; the names go before the materials move
	function s.fs_apply_codes(e,tp)
		s.fs_reset_codes()
		if s.fs_opponents_battle_phase(tp) then
			s.fs_code_effects={}
			for tc in aux.Next(Duel.GetMatchingGroup(Card.IsFaceup,tp,0,LOCATION_MZONE,nil)) do
				local e1=Effect.CreateEffect(e:GetHandler())
				e1:SetType(EFFECT_TYPE_SINGLE)
				e1:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
				e1:SetCode(EFFECT_CHANGE_CODE)
				e1:SetValue(74677422)
				e1:SetReset(RESET_EVENT+RESETS_STANDARD)
				tc:RegisterEffect(e1)
				table.insert(s.fs_code_effects,e1)
			end
		end
	end
	function s.fs_reset_codes()
		if s.fs_code_effects then
			for _,te in ipairs(s.fs_code_effects) do
				te:Reset()
			end
		end
		s.fs_code_effects=nil
	end
	function s.fs_stage_x_operation(e,tc,tp,stage)
		if stage==FusionSpell.STAGE_BEFORE_MOVE_MATERIAL then
			s.fs_reset_codes()
		end
	end
	function s.fs_fusion_effect(c)
		return FusionSpell.CreateSummonEffect(c,{
			fusfilter=s.fs_fusfilter,
			pre_select_mat_opponent_location=s.fs_pre_select_mat_opponent_location,
			additional_fcheck=s.fs_fcheck,
			stage_x_operation=s.fs_stage_x_operation
		})
	end
end
